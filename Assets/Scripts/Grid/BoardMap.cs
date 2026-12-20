using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace Grid
{
    public enum BoardMapTileKind
    {
        Floor,
        Wall
    }

    [Serializable]
    public class BoardMapTile
    {
        public Vector2Int position;
        public BoardMapTileKind kind = BoardMapTileKind.Floor;

        // Only used when the map turns off noise heights.
        public int height;

        // Floor tile type from TileData. Ignored for walls.
        public string tileId = BoardMapData.DefaultTileId;

        public BoardMapTile Copy()
        {
            return new BoardMapTile
            {
                position = position,
                kind = kind,
                height = height,
                tileId = tileId
            };
        }
    }

    // A color stored as plain numbers. UnityEngine.Color can't go through the JSON save file
    // (its linear/gamma properties return more Colors forever), but the picked board is saved
    // with the fight, so map colors use this instead.
    [Serializable]
    public struct BoardColor
    {
        public float r;
        public float g;
        public float b;
        public float a;

        public BoardColor(Color color)
        {
            r = color.r;
            g = color.g;
            b = color.b;
            a = color.a;
        }

        public static implicit operator Color(BoardColor color) => new Color(color.r, color.g, color.b, color.a);

        public static implicit operator BoardColor(Color color) => new BoardColor(color);
    }

    [Serializable]
    public class BoardColorScheme
    {
        // Off: the board and background use the normal colors.
        public bool enabled;

        // Plain floor tiles at height 0, 1 and 2. Special tile types keep their own color.
        // Replace: by default the save loader adds saved entries onto these three defaults
        // instead of replacing them, which would leave the defaults in front after a reload.
        [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public List<BoardColor> heightColors = new List<BoardColor>
        {
            new Color(0.17f, 0.25f, 0.32f),
            new Color(0.22f, 0.32f, 0.40f),
            new Color(0.30f, 0.42f, 0.51f)
        };

        public BoardColor wallColor = new Color(0.10f, 0.11f, 0.13f);

        // Background tiles pick randomly from these. Empty keeps the normal background.
        public List<BoardColor> backgroundColors = new List<BoardColor>();

        // The glowing traces in the background grid. HDR: channels past 1 glow under bloom. Starts at the traces'
        // usual color; the game reads the real usual color from their material and goes back to it after the fight.
        public BoardColor traceColor = new Color(0f, 0.8375f, 1.7647f, 1f);

        public Color GetHeightColor(int height)
        {
            if (heightColors == null || heightColors.Count == 0)
                return Color.gray;

            return heightColors[Mathf.Clamp(height, 0, heightColors.Count - 1)];
        }

        public BoardColorScheme Copy()
        {
            return new BoardColorScheme
            {
                enabled = enabled,
                heightColors = heightColors != null ? new List<BoardColor>(heightColors) : new List<BoardColor>(),
                wallColor = wallColor,
                backgroundColors = backgroundColors != null
                    ? new List<BoardColor>(backgroundColors)
                    : new List<BoardColor>(),
                traceColor = traceColor
            };
        }
    }

    // Plain data for one board. Kept separate from the asset so a fight can save the
    // board it picked without the save file needing to reference a Unity asset.
    [Serializable]
    public class BoardMapData
    {
        public const string DefaultTileId = "basic";
        public const int MaxHeight = 2;
        public const int DefaultEnemyMinDistance = 2;
        public const int DefaultEnemyMaxDistance = 3;

        // Every tile on the board. A position with no entry is a hole.
        public List<BoardMapTile> tiles = new List<BoardMapTile>();

        // Roll random heights each fight (like the default board) instead of using painted heights.
        public bool useNoiseHeights = true;

        // The player starts on one of these. Empty uses the default spawn rule.
        public List<Vector2Int> playerSpawns = new List<Vector2Int>();

        // Enemies start on these. Missing spots fall back to the default spawn rule.
        public List<Vector2Int> enemySpawns = new List<Vector2Int>();

        // When on, enemy N in the encounter list starts on enemy spawn N (for elites and bosses).
        // When off, enemies are shuffled across the spawns.
        public bool enemySpawnsInOrder;

        // Enemies without a spawn tile start this many steps from the player (walking around holes
        // and walls). Used for every enemy when the map has no enemy spawns.
        public int enemyMinDistance = DefaultEnemyMinDistance;
        public int enemyMaxDistance = DefaultEnemyMaxDistance;

        public BoardColorScheme colors = new BoardColorScheme();

        public BoardMapTile GetTile(Vector2Int position)
        {
            return tiles.FirstOrDefault(tile => tile != null && tile.position == position);
        }

        public BoardMapData Copy()
        {
            return new BoardMapData
            {
                tiles = tiles.Where(tile => tile != null).Select(tile => tile.Copy()).ToList(),
                useNoiseHeights = useNoiseHeights,
                playerSpawns = new List<Vector2Int>(playerSpawns),
                enemySpawns = new List<Vector2Int>(enemySpawns),
                enemySpawnsInOrder = enemySpawnsInOrder,
                enemyMinDistance = enemyMinDistance,
                enemyMaxDistance = enemyMaxDistance,
                colors = colors?.Copy() ?? new BoardColorScheme()
            };
        }
    }

    [CreateAssetMenu(fileName = "BoardMap", menuName = "Game/Board Map")]
    public class BoardMap : ScriptableObject
    {
        public BoardMapData data = new BoardMapData();
    }
}
