using System.Collections.Generic;
using System.Linq;
using Entities.Enemies;
using Grid;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;

namespace EditorTests
{
    public class BoardGeneratorTests
    {
        [Test]
        public void Generate_WithoutMap_BuildsDefaultHexagon()
        {
            GeneratedBoard board = BoardGenerator.Generate(null, 2, "basic", 123, 0.3f);

            Assert.That(board.Tiles.Keys, Is.EquivalentTo(HexGridManager.HexesInRadius(2)));
            Assert.That(board.Tiles.Values.All(id => id == "basic"), Is.True);
            Assert.That(board.Heights.Values.All(height => height >= 0 && height <= BoardMapData.MaxHeight), Is.True);
            Assert.That(board.Walls, Is.Empty);
            Assert.That(board.PlayerSpawns, Is.Empty);
            Assert.That(board.EnemySpawns, Is.Empty);
        }

        [Test]
        public void Generate_SameSeed_GivesSameHeights()
        {
            GeneratedBoard first = BoardGenerator.Generate(null, 3, "basic", 42, 0.3f);
            GeneratedBoard second = BoardGenerator.Generate(null, 3, "basic", 42, 0.3f);

            Assert.That(second.Heights, Is.EquivalentTo(first.Heights));
        }

        [Test]
        public void Generate_WithMap_UsesPaintedFloorsWallsAndHeights()
        {
            BoardMapData map = new BoardMapData
            {
                useNoiseHeights = false,
                tiles = new List<BoardMapTile>
                {
                    Floor(0, 0, 2),
                    Floor(1, 0, 5),
                    Wall(2, 0),
                    // Painted as both: the floor wins.
                    Wall(0, 0)
                },
                playerSpawns = new List<Vector2Int> { new Vector2Int(0, 0), new Vector2Int(2, 0) },
                enemySpawns = new List<Vector2Int> { new Vector2Int(1, 0), new Vector2Int(9, 9) },
                enemySpawnsInOrder = true
            };

            GeneratedBoard board = BoardGenerator.Generate(map, 4, "basic", 7, 0.3f);

            Assert.That(board.Tiles.Keys, Is.EquivalentTo(new[] { new Vector2Int(0, 0), new Vector2Int(1, 0) }));
            Assert.That(board.Heights[new Vector2Int(0, 0)], Is.EqualTo(2));
            Assert.That(board.Heights[new Vector2Int(1, 0)], Is.EqualTo(BoardMapData.MaxHeight));
            Assert.That(board.Walls, Is.EquivalentTo(new[] { new Vector2Int(2, 0) }));

            // Spawns on walls or holes are dropped.
            Assert.That(board.PlayerSpawns, Is.EqualTo(new[] { new Vector2Int(0, 0) }));
            Assert.That(board.EnemySpawns, Is.EqualTo(new[] { new Vector2Int(1, 0) }));
            Assert.That(board.EnemySpawnsInOrder, Is.True);
        }

        [Test]
        public void Generate_WithUnknownTileType_FallsBackToDefault()
        {
            BoardMapData map = new BoardMapData
            {
                tiles = new List<BoardMapTile> { new BoardMapTile { position = Vector2Int.zero, tileId = "not-a-tile" } }
            };

            GeneratedBoard board = BoardGenerator.Generate(map, 4, "basic", 1, 0.3f);

            Assert.That(board.Tiles[Vector2Int.zero], Is.EqualTo("basic"));
        }

        [Test]
        public void Generate_WithOnlyWalls_UsesDefaultBoard()
        {
            BoardMapData map = new BoardMapData { tiles = new List<BoardMapTile> { Wall(0, 0) } };

            GeneratedBoard board = BoardGenerator.Generate(map, 1, "basic", 1, 0.3f);

            Assert.That(board.Tiles.Keys, Is.EquivalentTo(HexGridManager.HexesInRadius(1)));
            Assert.That(board.Walls, Is.Empty);
        }

        [Test]
        public void PickBoard_ReturnsCopyOfOneOfTheMaps()
        {
            BoardMap asset = ScriptableObject.CreateInstance<BoardMap>();
            asset.data.tiles.Add(Floor(0, 0, 1));
            EncounterData encounter = new EncounterData { maps = new List<BoardMap> { null, asset } };

            try
            {
                BoardMapData picked = encounter.PickBoard(new RandomState(5));
                picked.tiles[0].height = 2;

                Assert.That(picked, Is.Not.SameAs(asset.data));
                Assert.That(asset.data.tiles[0].height, Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void PickBoard_WithNoMaps_ReturnsNull()
        {
            EncounterData encounter = new EncounterData();

            Assert.That(encounter.PickBoard(new RandomState(5)), Is.Null);
        }

        // The game saves a checkpoint before the fight starts, so the board must already be
        // picked on the runtime copy or a reload falls back to the default board.
        [Test]
        public void CreateRuntimeCopy_PicksBoardImmediately()
        {
            BoardMap asset = ScriptableObject.CreateInstance<BoardMap>();
            asset.data.tiles.Add(Floor(2, 1, 1));
            EncounterData encounter = new EncounterData { maps = new List<BoardMap> { asset } };

            try
            {
                EncounterData copy = encounter.CreateRuntimeCopy(11);

                Assert.That(copy.SelectedBoard, Is.Not.Null);
                Assert.That(copy.SelectedBoard, Is.Not.SameAs(asset.data));
                Assert.That(copy.SelectedBoard.tiles[0].position, Is.EqualTo(new Vector2Int(2, 1)));
            }
            finally
            {
                Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void CreateRuntimeCopy_WithNoMaps_LeavesBoardUnpicked()
        {
            EncounterData copy = new EncounterData().CreateRuntimeCopy(11);

            Assert.That(copy.SelectedBoard, Is.Null);
        }

        [Test]
        public void Generate_OnlyPassesColorsWhenEnabled()
        {
            BoardMapData map = new BoardMapData { tiles = new List<BoardMapTile> { Floor(0, 0, 0) } };

            Assert.That(BoardGenerator.Generate(map, 4, "basic", 1, 0.3f).Colors, Is.Null);

            map.colors.enabled = true;
            Assert.That(BoardGenerator.Generate(map, 4, "basic", 1, 0.3f).Colors, Is.SameAs(map.colors));
        }

        [Test]
        public void Generate_PassesEnemyDistance()
        {
            BoardMapData map = new BoardMapData
            {
                tiles = new List<BoardMapTile> { Floor(0, 0, 0) },
                enemyMinDistance = 4,
                enemyMaxDistance = 6
            };

            GeneratedBoard board = BoardGenerator.Generate(map, 4, "basic", 1, 0.3f);

            Assert.That(board.EnemyMinDistance, Is.EqualTo(4));
            Assert.That(board.EnemyMaxDistance, Is.EqualTo(6));
        }

        [Test]
        public void Generate_KeepsEnemyDistanceUsable()
        {
            BoardMapData map = new BoardMapData
            {
                tiles = new List<BoardMapTile> { Floor(0, 0, 0) },
                enemyMinDistance = 0,
                enemyMaxDistance = -2
            };

            GeneratedBoard board = BoardGenerator.Generate(map, 4, "basic", 1, 0.3f);

            Assert.That(board.EnemyMinDistance, Is.EqualTo(1));
            Assert.That(board.EnemyMaxDistance, Is.EqualTo(1));
        }

        [Test]
        public void Generate_WithoutMap_UsesDefaultEnemyDistance()
        {
            GeneratedBoard board = BoardGenerator.Generate(null, 3, "basic", 1, 0.3f);

            Assert.That(board.EnemyMinDistance, Is.EqualTo(BoardMapData.DefaultEnemyMinDistance));
            Assert.That(board.EnemyMaxDistance, Is.EqualTo(BoardMapData.DefaultEnemyMaxDistance));
        }

        [Test]
        public void Copy_KeepsEnemyDistance()
        {
            BoardMapData copy = new BoardMapData { enemyMinDistance = 3, enemyMaxDistance = 5 }.Copy();

            Assert.That(copy.enemyMinDistance, Is.EqualTo(3));
            Assert.That(copy.enemyMaxDistance, Is.EqualTo(5));
        }

        // Fights saved before maps had an enemy distance keep the old 2-3 tiles when loaded.
        [Test]
        public void EnemyDistance_MissingFromSave_UsesDefault()
        {
            BoardMapData loaded = JsonConvert.DeserializeObject<BoardMapData>("{\"tiles\":[]}");

            Assert.That(loaded.enemyMinDistance, Is.EqualTo(BoardMapData.DefaultEnemyMinDistance));
            Assert.That(loaded.enemyMaxDistance, Is.EqualTo(BoardMapData.DefaultEnemyMaxDistance));
        }

        [Test]
        public void Copy_CopiesColorsSeparately()
        {
            BoardMapData original = new BoardMapData();
            original.colors.enabled = true;
            original.colors.backgroundColors.Add(Color.red);

            BoardMapData copy = original.Copy();
            copy.colors.heightColors[0] = Color.green;
            copy.colors.backgroundColors.Add(Color.blue);

            Assert.That(copy.colors.enabled, Is.True);
            Assert.That((Color)original.colors.heightColors[0], Is.Not.EqualTo(Color.green));
            Assert.That(original.colors.backgroundColors.Count, Is.EqualTo(1));
        }

        // The picked board is saved with the fight as JSON. The loader used to append saved
        // height colors onto the three defaults, so a reloaded fight showed the default colors.
        [Test]
        public void ColorScheme_SurvivesJsonRoundTrip()
        {
            BoardMapData original = new BoardMapData();
            original.colors.enabled = true;
            original.colors.heightColors = new List<BoardColor> { Color.red, Color.green, Color.blue };
            original.colors.backgroundColors.Add(Color.yellow);

            BoardMapData loaded = JsonConvert.DeserializeObject<BoardMapData>(JsonConvert.SerializeObject(original));

            Assert.That(loaded.colors.heightColors.Count, Is.EqualTo(3));
            Assert.That((Color)loaded.colors.heightColors[0], Is.EqualTo(Color.red));
            Assert.That((Color)loaded.colors.heightColors[2], Is.EqualTo(Color.blue));
            Assert.That((Color)loaded.colors.backgroundColors[0], Is.EqualTo(Color.yellow));
        }

        [Test]
        public void GetHeightColor_ClampsHeight()
        {
            BoardColorScheme scheme = new BoardColorScheme();

            Assert.That(scheme.GetHeightColor(-1), Is.EqualTo((Color)scheme.heightColors[0]));
            Assert.That(scheme.GetHeightColor(9), Is.EqualTo((Color)scheme.heightColors[2]));
        }

        private static BoardMapTile Floor(int col, int row, int height)
        {
            return new BoardMapTile { position = new Vector2Int(col, row), height = height };
        }

        private static BoardMapTile Wall(int col, int row)
        {
            return new BoardMapTile { position = new Vector2Int(col, row), kind = BoardMapTileKind.Wall };
        }
    }
}
