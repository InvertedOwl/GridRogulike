using System.Collections.Generic;
using System.Linq;
using Grid;
using Types.Tiles;
using UnityEditor;
using UnityEngine;

namespace GridRoguelike.EditorTools
{
    // Paint a BoardMap right in the inspector: pick a brush, then click or drag on the hexes.
    [CustomEditor(typeof(BoardMap))]
    public class BoardMapEditor : Editor
    {
        private enum Brush
        {
            Floor,
            Hole,
            Wall,
            Height0,
            Height1,
            Height2,
            TileType,
            PlayerSpawn,
            EnemySpawn,
            ClearSpawn
        }

        private static readonly string[] BrushLabels =
        {
            "Floor", "Hole", "Wall", "Height 0", "Height 1",
            "Height 2", "Tile type", "Player spawn", "Enemy spawn", "Clear spawn"
        };

        private const int DefaultRadius = 4;
        private const float MaxPixelsPerUnit = 40f;
        private const float GridMargin = 8f;

        private static readonly Color HoleColor = new Color(0.5f, 0.5f, 0.5f, 0.35f);
        private static readonly Color WallColor = new Color(0.12f, 0.12f, 0.14f);
        private static readonly Color NoiseFloorColor = new Color(0.45f, 0.53f, 0.6f);
        private static readonly Color[] HeightColors =
        {
            new Color(0.33f, 0.41f, 0.49f),
            new Color(0.47f, 0.56f, 0.64f),
            new Color(0.63f, 0.72f, 0.79f)
        };
        private static readonly Color HoverColor = new Color(1f, 0.85f, 0.2f);
        private static readonly Color PlayerSpawnColor = new Color(0.35f, 0.75f, 1f);
        private static readonly Color EnemySpawnColor = new Color(1f, 0.4f, 0.35f);

        // Static so the chosen brush stays picked when you switch between map assets.
        private static Brush _brush = Brush.Floor;
        private static int _tileTypeIndex;

        private int _newBoardRadius = DefaultRadius;

        // For each floor tile, how many floor tiles are 0, 1, 2... steps away from it. Only rebuilt
        // when the floors change, since the inspector repaints constantly.
        private Dictionary<Vector2Int, int[]> _stepCounts;
        private int _stepCountsKey;
        private Vector2Int? _lastPainted;
        private int _paintUndoGroup;
        private GUIStyle _labelStyle;

        public override bool RequiresConstantRepaint()
        {
            // Keeps the hover highlight following the mouse.
            return true;
        }

        public override void OnInspectorGUI()
        {
            BoardMap map = (BoardMap)target;
            if (map.data == null)
                map.data = new BoardMapData();

            BoardMapData data = map.data;

            DrawSettings(map, data);
            EditorGUILayout.Space();
            DrawColors(map, data);
            EditorGUILayout.Space();
            DrawBrushes();
            EditorGUILayout.Space();
            Vector2Int? hovered = DrawBoard(map, data);
            DrawHoverInfo(data, hovered);
            EditorGUILayout.Space();
            DrawValidation(data);
            EditorGUILayout.Space();
            DrawBoardButtons(map, data);
        }

        private void DrawSettings(BoardMap map, BoardMapData data)
        {
            EditorGUI.BeginChangeCheck();
            bool useNoiseHeights = EditorGUILayout.Toggle(
                new GUIContent("Random heights", "Roll heights each fight like the default board. Painted heights are ignored."),
                data.useNoiseHeights);
            bool enemySpawnsInOrder = EditorGUILayout.Toggle(
                new GUIContent("Enemy spawns in order", "Enemy N in the encounter starts on enemy spawn N. Off shuffles enemies across the spawns."),
                data.enemySpawnsInOrder);

            int enemyMinDistance = data.enemyMinDistance;
            int enemyMaxDistance = data.enemyMaxDistance;
            if (data.enemySpawns.Count == 0)
                EnemyDistanceSlider(data, ref enemyMinDistance, ref enemyMaxDistance);

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(map, "Change Board Map Settings");
                data.useNoiseHeights = useNoiseHeights;
                data.enemySpawnsInOrder = enemySpawnsInOrder;
                data.enemyMinDistance = enemyMinDistance;
                data.enemyMaxDistance = enemyMaxDistance;
                EditorUtility.SetDirty(map);
            }
        }

        // A range slider with the closest and farthest distance typed at either end.
        private void EnemyDistanceSlider(BoardMapData data, ref int min, ref int max)
        {
            int farthest = StepCounts(data).Values.Select(counts => counts.Length - 1).DefaultIfEmpty(0).Max();
            int limit = Mathf.Max(farthest, max, BoardMapData.DefaultEnemyMaxDistance);

            Rect row = EditorGUILayout.GetControlRect();
            Rect field = EditorGUI.PrefixLabel(row, new GUIContent(
                "Enemy distance",
                "How many tiles away from the player enemies start, counted by walking around holes and walls. " +
                "Paint enemy spawns to place them exactly instead."));

            const float numberWidth = 32f;
            const float gap = 4f;
            Rect minRect = new Rect(field.x, field.y, numberWidth, field.height);
            Rect maxRect = new Rect(field.xMax - numberWidth, field.y, numberWidth, field.height);
            Rect sliderRect = Rect.MinMaxRect(minRect.xMax + gap, field.y, maxRect.x - gap, field.yMax);

            int indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;

            float minValue = min;
            float maxValue = max;
            EditorGUI.MinMaxSlider(sliderRect, ref minValue, ref maxValue, 1f, limit);
            int newMin = EditorGUI.IntField(minRect, Mathf.RoundToInt(minValue));
            int newMax = EditorGUI.IntField(maxRect, Mathf.RoundToInt(maxValue));

            EditorGUI.indentLevel = indent;

            newMin = Mathf.Max(1, newMin);
            newMax = Mathf.Max(1, newMax);
            if (newMin > newMax)
            {
                // Typing past the other end drags it along.
                if (newMax != max)
                    newMin = newMax;
                else
                    newMax = newMin;
            }

            min = newMin;
            max = newMax;
        }

        // "2-3 tiles", or "2 tiles" when both ends match.
        internal static string EnemyDistanceText(BoardMapData data)
        {
            int min = Mathf.Max(1, data.enemyMinDistance);
            int max = Mathf.Max(min, data.enemyMaxDistance);
            return (min == max ? min.ToString() : $"{min}-{max}") + (max == 1 ? " tile" : " tiles");
        }

        private void DrawColors(BoardMap map, BoardMapData data)
        {
            if (data.colors == null)
                data.colors = new BoardColorScheme();

            BoardColorScheme colors = data.colors;
            EditorGUILayout.LabelField("Colors", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            bool enabled = EditorGUILayout.Toggle(
                new GUIContent("Custom colors", "Use these colors for this map's fights. Off uses the normal tile, " +
                                                "background and trace colors, so a default-looking map needs none set."),
                colors.enabled);

            Color[] heightColors = new Color[BoardMapData.MaxHeight + 1];
            Color wallColor = colors.wallColor;
            Color traceColor = colors.traceColor;
            List<Color> backgroundColors = colors.backgroundColors?.Select(color => (Color)color).ToList() ?? new List<Color>();
            int removeIndex = -1;
            bool addBackground = false;

            using (new EditorGUI.DisabledScope(!enabled))
            {
                for (int height = 0; height < heightColors.Length; height++)
                {
                    heightColors[height] = ColorField(
                        $"Height {height}",
                        "Plain floor tiles at this height. Special tile types keep their own color.",
                        colors.GetHeightColor(height));
                }

                wallColor = ColorField("Wall", "Wall tiles.", wallColor);
                traceColor = EditorGUILayout.ColorField(
                    new GUIContent("Traces", "The glowing traces in the background grid. HDR: raise Intensity in the " +
                                             "picker to make them glow. They go back to their usual color after the fight."),
                    traceColor, true, true, true);

                EditorGUILayout.LabelField(new GUIContent(
                    "Background",
                    "Background tiles pick randomly from these. Leave empty to keep the normal background."));

                for (int i = 0; i < backgroundColors.Count; i++)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        backgroundColors[i] = ColorField($"    Color {i + 1}", null, backgroundColors[i]);
                        if (GUILayout.Button("-", GUILayout.Width(22f)))
                            removeIndex = i;
                    }
                }

                if (backgroundColors.Count == 0)
                    EditorGUILayout.LabelField("    None: the normal background is kept.", EditorStyles.miniLabel);

                if (GUILayout.Button("Add background color"))
                    addBackground = true;
            }

            if (!EditorGUI.EndChangeCheck() && removeIndex < 0 && !addBackground)
                return;

            Undo.RecordObject(map, "Change Board Colors");
            colors.enabled = enabled;
            colors.heightColors = heightColors.Select(color => (BoardColor)color).ToList();
            colors.wallColor = wallColor;
            colors.traceColor = traceColor;

            if (removeIndex >= 0)
                backgroundColors.RemoveAt(removeIndex);

            if (addBackground)
            {
                backgroundColors.Add(backgroundColors.Count > 0
                    ? backgroundColors[backgroundColors.Count - 1]
                    : new Color(0.25f, 0.36f, 0.3f));
            }

            colors.backgroundColors = backgroundColors.Select(color => (BoardColor)color).ToList();
            EditorUtility.SetDirty(map);
        }

        private static Color ColorField(string label, string tooltip, Color color)
        {
            return EditorGUILayout.ColorField(new GUIContent(label, tooltip), color, true, false, false);
        }

        private void DrawBrushes()
        {
            EditorGUILayout.LabelField("Brush", EditorStyles.boldLabel);
            _brush = (Brush)GUILayout.SelectionGrid((int)_brush, BrushLabels, 5);

            if (_brush == Brush.TileType)
            {
                string[] tileIds = PaintableTileIds();
                _tileTypeIndex = Mathf.Clamp(_tileTypeIndex, 0, Mathf.Max(0, tileIds.Length - 1));
                _tileTypeIndex = EditorGUILayout.Popup("Tile type", _tileTypeIndex, tileIds);
            }

            EditorGUILayout.HelpBox(
                "Click or drag on the board to paint. Faded hexes are holes: paint Floor on them to add tiles.",
                MessageType.None);
        }

        // Returns the hovered position, if any.
        private Vector2Int? DrawBoard(BoardMap map, BoardMapData data)
        {
            List<Vector2Int> positions = DisplayPositions(data);
            List<Vector2> centers = positions
                .Select(position => HexGridManager.GetHexCenter(position.x, position.y))
                .ToList();

            float minX = centers.Min(center => center.x);
            float maxX = centers.Max(center => center.x);
            float minY = centers.Min(center => center.y);
            float maxY = centers.Max(center => center.y);

            // GetHexCenter lays out hexes that are 1 unit from top point to bottom point.
            float hexWidthUnits = Mathf.Sqrt(3f) / 2f;
            float spanX = maxX - minX + hexWidthUnits;
            float spanY = maxY - minY + 1f;

            float availableWidth = Mathf.Max(100f, EditorGUIUtility.currentViewWidth - 40f - GridMargin * 2f);
            float pixelsPerUnit = Mathf.Min(MaxPixelsPerUnit, availableWidth / spanX);
            float boardHeight = spanY * pixelsPerUnit + GridMargin * 2f;

            Rect rect = GUILayoutUtility.GetRect(availableWidth, boardHeight, GUILayout.ExpandWidth(true));
            float offsetX = rect.x + (rect.width - spanX * pixelsPerUnit) / 2f;
            float offsetY = rect.y + GridMargin;
            float cornerRadius = 0.5f * pixelsPerUnit;

            Vector2 ToScreen(Vector2 center)
            {
                return new Vector2(
                    offsetX + (center.x - minX + hexWidthUnits / 2f) * pixelsPerUnit,
                    // Flip y: rows go up in the game but down in the inspector.
                    offsetY + (maxY - center.y + 0.5f) * pixelsPerUnit);
            }

            Event current = Event.current;
            Vector2Int? hovered = null;
            if (rect.Contains(current.mousePosition))
            {
                float bestDistance = cornerRadius;
                for (int i = 0; i < positions.Count; i++)
                {
                    float distance = Vector2.Distance(ToScreen(centers[i]), current.mousePosition);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        hovered = positions[i];
                    }
                }
            }

            HandlePaintInput(map, data, rect, hovered);

            if (current.type == EventType.Repaint)
            {
                BoardColorScheme scheme = ActiveScheme(data);
                Color boardBackground = new Color(0f, 0f, 0f, 0.15f);
                if (scheme?.backgroundColors != null && scheme.backgroundColors.Count > 0)
                {
                    boardBackground = scheme.backgroundColors[0];
                    boardBackground.a = 1f;
                }
                EditorGUI.DrawRect(rect, boardBackground);

                for (int i = 0; i < positions.Count; i++)
                {
                    Vector2Int position = positions[i];
                    Vector2 screenCenter = ToScreen(centers[i]);
                    Vector3[] corners = HexCorners(screenCenter, cornerRadius - 1f);
                    BoardMapTile tile = data.GetTile(position);

                    if (tile == null)
                    {
                        Handles.color = HoleColor;
                        Handles.DrawAAPolyLine(1.5f, corners);
                    }
                    else
                    {
                        Handles.color = TileColor(data, tile);
                        Handles.DrawAAConvexPolygon(corners.Take(6).ToArray());
                    }

                    if (hovered == position)
                    {
                        Handles.color = HoverColor;
                        Handles.DrawAAPolyLine(3f, corners);
                    }

                    DrawTileLabel(data, tile, position, screenCenter, cornerRadius);
                }
            }

            return hovered;
        }

        private void HandlePaintInput(BoardMap map, BoardMapData data, Rect rect, Vector2Int? hovered)
        {
            Event current = Event.current;
            int controlId = GUIUtility.GetControlID(FocusType.Passive);

            switch (current.GetTypeForControl(controlId))
            {
                case EventType.MouseDown when current.button == 0 && rect.Contains(current.mousePosition):
                    GUIUtility.hotControl = controlId;
                    Undo.IncrementCurrentGroup();
                    _paintUndoGroup = Undo.GetCurrentGroup();
                    _lastPainted = null;
                    if (hovered.HasValue)
                        Paint(map, data, hovered.Value);
                    current.Use();
                    break;

                case EventType.MouseDrag when GUIUtility.hotControl == controlId:
                    if (hovered.HasValue)
                        Paint(map, data, hovered.Value);
                    current.Use();
                    break;

                case EventType.MouseUp when GUIUtility.hotControl == controlId:
                    GUIUtility.hotControl = 0;
                    _lastPainted = null;
                    Undo.CollapseUndoOperations(_paintUndoGroup);
                    current.Use();
                    break;
            }
        }

        private void Paint(BoardMap map, BoardMapData data, Vector2Int position)
        {
            // Dragging over the same hex shouldn't repaint it every frame.
            if (_lastPainted == position)
                return;

            _lastPainted = position;
            Undo.RecordObject(map, "Paint Board Map");

            BoardMapTile tile = data.GetTile(position);
            switch (_brush)
            {
                case Brush.Floor:
                    GetOrAddTile(data, position).kind = BoardMapTileKind.Floor;
                    break;

                case Brush.Hole:
                    data.tiles.RemoveAll(existing => existing == null || existing.position == position);
                    RemoveSpawns(data, position);
                    break;

                case Brush.Wall:
                    GetOrAddTile(data, position).kind = BoardMapTileKind.Wall;
                    RemoveSpawns(data, position);
                    break;

                case Brush.Height0:
                case Brush.Height1:
                case Brush.Height2:
                    if (tile?.kind == BoardMapTileKind.Wall)
                        return;
                    GetOrAddTile(data, position).height = _brush - Brush.Height0;
                    break;

                case Brush.TileType:
                    if (tile?.kind == BoardMapTileKind.Wall)
                        return;
                    string[] tileIds = PaintableTileIds();
                    if (tileIds.Length == 0)
                        return;
                    GetOrAddTile(data, position).tileId = tileIds[Mathf.Clamp(_tileTypeIndex, 0, tileIds.Length - 1)];
                    break;

                case Brush.PlayerSpawn:
                    if (tile?.kind != BoardMapTileKind.Floor)
                        return;
                    data.enemySpawns.Remove(position);
                    if (!data.playerSpawns.Contains(position))
                        data.playerSpawns.Add(position);
                    break;

                case Brush.EnemySpawn:
                    if (tile?.kind != BoardMapTileKind.Floor)
                        return;
                    data.playerSpawns.Remove(position);
                    if (!data.enemySpawns.Contains(position))
                        data.enemySpawns.Add(position);
                    break;

                case Brush.ClearSpawn:
                    RemoveSpawns(data, position);
                    break;
            }

            EditorUtility.SetDirty(map);
        }

        private static BoardMapTile GetOrAddTile(BoardMapData data, Vector2Int position)
        {
            BoardMapTile tile = data.GetTile(position);
            if (tile != null)
                return tile;

            tile = new BoardMapTile { position = position };
            data.tiles.Add(tile);
            return tile;
        }

        private static void RemoveSpawns(BoardMapData data, Vector2Int position)
        {
            data.playerSpawns.Remove(position);
            data.enemySpawns.Remove(position);
        }

        private void DrawTileLabel(
            BoardMapData data,
            BoardMapTile tile,
            Vector2Int position,
            Vector2 screenCenter,
            float cornerRadius)
        {
            string text = null;
            Color textColor = Color.white;

            int enemySpawnIndex = data.enemySpawns.IndexOf(position);
            if (data.playerSpawns.Contains(position))
            {
                text = "P";
                textColor = PlayerSpawnColor;
            }
            else if (enemySpawnIndex >= 0)
            {
                text = "E" + (enemySpawnIndex + 1);
                textColor = EnemySpawnColor;
            }
            else if (tile != null && tile.kind == BoardMapTileKind.Floor)
            {
                if (!string.IsNullOrEmpty(tile.tileId) && tile.tileId != BoardMapData.DefaultTileId)
                    text = tile.tileId.Length > 3 ? tile.tileId.Substring(0, 3) : tile.tileId;
                else if (!data.useNoiseHeights)
                    text = tile.height.ToString();
            }

            if (text == null)
                return;

            _labelStyle ??= new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                clipping = TextClipping.Overflow
            };
            _labelStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(cornerRadius * 0.7f), 8, 14);
            _labelStyle.normal.textColor = textColor;

            Rect labelRect = new Rect(
                screenCenter.x - cornerRadius,
                screenCenter.y - cornerRadius,
                cornerRadius * 2f,
                cornerRadius * 2f);
            GUI.Label(labelRect, text, _labelStyle);
        }

        private static void DrawHoverInfo(BoardMapData data, Vector2Int? hovered)
        {
            string text = "Hover a hex to see its details.";
            if (hovered.HasValue)
            {
                Vector2Int position = hovered.Value;
                BoardMapTile tile = data.GetTile(position);
                List<string> parts = new List<string> { $"({position.x}, {position.y})" };

                if (tile == null)
                {
                    parts.Add("hole");
                }
                else if (tile.kind == BoardMapTileKind.Wall)
                {
                    parts.Add("wall");
                }
                else
                {
                    parts.Add(string.IsNullOrEmpty(tile.tileId) ? BoardMapData.DefaultTileId : tile.tileId);
                    parts.Add(data.useNoiseHeights ? "random height" : $"height {tile.height}");
                }

                if (data.playerSpawns.Contains(position))
                    parts.Add("player spawn");

                int enemySpawnIndex = data.enemySpawns.IndexOf(position);
                if (enemySpawnIndex >= 0)
                    parts.Add($"enemy spawn {enemySpawnIndex + 1}");

                text = string.Join(", ", parts);
            }

            EditorGUILayout.LabelField(text, EditorStyles.miniLabel);
        }

        private void DrawValidation(BoardMapData data)
        {
            HashSet<Vector2Int> floors = new HashSet<Vector2Int>(data.tiles
                .Where(tile => tile != null && tile.kind == BoardMapTileKind.Floor)
                .Select(tile => tile.position));
            int wallCount = data.tiles.Count(tile => tile != null && tile.kind == BoardMapTileKind.Wall);

            EditorGUILayout.LabelField(
                $"{floors.Count} floor tiles, {wallCount} walls, {data.playerSpawns.Count} player spawns, {data.enemySpawns.Count} enemy spawns",
                EditorStyles.miniBoldLabel);

            if (floors.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "No floor tiles yet, so fights using this map get the default board. Use New board to start.",
                    MessageType.Warning);
                return;
            }

            if (data.playerSpawns.Count == 0)
                EditorGUILayout.HelpBox("No player spawn: the player starts on a random tile.", MessageType.Info);

            if (data.enemySpawns.Count == 0)
                DrawEnemyDistanceNote(data, floors);

            List<Vector2Int> starts = data.playerSpawns.Where(floors.Contains).ToList();
            if (starts.Count == 0)
                starts.Add(floors.First());

            foreach (Vector2Int start in starts)
            {
                HashSet<Vector2Int> reachable = FloodFill(start, floors);
                string from = data.playerSpawns.Contains(start) ? $"player spawn ({start.x}, {start.y})" : "the rest of the board";

                List<int> unreachableEnemies = data.enemySpawns
                    .Select((position, index) => (position, index))
                    .Where(spawn => !reachable.Contains(spawn.position))
                    .Select(spawn => spawn.index + 1)
                    .ToList();

                if (unreachableEnemies.Count > 0)
                {
                    EditorGUILayout.HelpBox(
                        $"Enemy spawn {string.Join(", ", unreachableEnemies)} can't be reached from {from}.",
                        MessageType.Error);
                }

                int unreachableFloors = floors.Count - reachable.Count;
                if (unreachableFloors > 0)
                {
                    EditorGUILayout.HelpBox(
                        $"{unreachableFloors} floor tiles can't be reached from {from}.",
                        MessageType.Warning);
                }
            }
        }

        // How many enemies fit at the map's enemy distance: from the worst painted player spawn, or
        // from the best tile when the player can start anywhere (the game picks a tile they all fit).
        private void DrawEnemyDistanceNote(BoardMapData data, HashSet<Vector2Int> floors)
        {
            Dictionary<Vector2Int, int[]> stepCounts = StepCounts(data);
            int min = Mathf.Max(1, data.enemyMinDistance);
            int max = Mathf.Max(min, data.enemyMaxDistance);
            string distance = EnemyDistanceText(data);

            int CountInRange(int[] counts)
            {
                int total = 0;
                for (int steps = min; steps <= max && steps < counts.Length; steps++)
                    total += counts[steps];
                return total;
            }

            List<Vector2Int> playerStarts = data.playerSpawns.Where(floors.Contains).ToList();
            int room = playerStarts.Count > 0
                ? playerStarts.Min(start => CountInRange(stepCounts[start]))
                : stepCounts.Values.Select(CountInRange).DefaultIfEmpty(0).Max();

            if (room == 0)
            {
                string from = playerStarts.Count == 0 ? "any tile" : playerStarts.Count == 1 ? "the player spawn" : "a player spawn";
                EditorGUILayout.HelpBox(
                    $"No enemy spawns, and nothing is {distance} from {from}. Enemies will start as close to that as the board allows.",
                    MessageType.Warning);
                return;
            }

            EditorGUILayout.HelpBox(
                $"No enemy spawns: enemies start {distance} from the player. There's room for {room} " +
                (room == 1 ? "enemy" : "enemies") + " that far away" +
                (playerStarts.Count > 1 ? " from every player spawn." : "."),
                MessageType.Info);
        }

        private Dictionary<Vector2Int, int[]> StepCounts(BoardMapData data)
        {
            HashSet<Vector2Int> floors = new HashSet<Vector2Int>(data.tiles
                .Where(tile => tile != null && tile.kind == BoardMapTileKind.Floor)
                .Select(tile => tile.position));

            int key = floors.Count;
            foreach (Vector2Int position in floors)
                key += position.GetHashCode() * 486187739;

            if (_stepCounts != null && key == _stepCountsKey)
                return _stepCounts;

            _stepCounts = new Dictionary<Vector2Int, int[]>();
            foreach (Vector2Int start in floors)
            {
                Dictionary<Vector2Int, int> steps = new Dictionary<Vector2Int, int> { [start] = 0 };
                Queue<Vector2Int> queue = new Queue<Vector2Int>();
                queue.Enqueue(start);

                while (queue.Count > 0)
                {
                    Vector2Int current = queue.Dequeue();
                    foreach (Vector2Int neighbor in HexGridManager.AdjacentHexes(current))
                    {
                        if (floors.Contains(neighbor) && !steps.ContainsKey(neighbor))
                        {
                            steps[neighbor] = steps[current] + 1;
                            queue.Enqueue(neighbor);
                        }
                    }
                }

                int[] counts = new int[steps.Values.Max() + 1];
                foreach (int step in steps.Values)
                    counts[step]++;
                _stepCounts[start] = counts;
            }

            _stepCountsKey = key;
            return _stepCounts;
        }

        private static HashSet<Vector2Int> FloodFill(Vector2Int start, HashSet<Vector2Int> floors)
        {
            HashSet<Vector2Int> reached = new HashSet<Vector2Int> { start };
            Queue<Vector2Int> queue = new Queue<Vector2Int>();
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                foreach (Vector2Int neighbor in HexGridManager.AdjacentHexes(queue.Dequeue()))
                {
                    if (floors.Contains(neighbor) && reached.Add(neighbor))
                        queue.Enqueue(neighbor);
                }
            }

            return reached;
        }

        private void DrawBoardButtons(BoardMap map, BoardMapData data)
        {
            EditorGUILayout.LabelField("Board", EditorStyles.boldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                _newBoardRadius = Mathf.Clamp(EditorGUILayout.IntField("Radius", _newBoardRadius), 1, 8);
                if (GUILayout.Button("New board", GUILayout.Width(90f)) &&
                    (data.tiles.Count == 0 || EditorUtility.DisplayDialog(
                        "Replace board?",
                        "This replaces every tile and spawn on this map with a plain hexagon.",
                        "Replace",
                        "Cancel")))
                {
                    Undo.RecordObject(map, "New Board");
                    data.tiles = HexGridManager.HexesInRadius(_newBoardRadius)
                        .Select(position => new BoardMapTile { position = position })
                        .ToList();
                    data.playerSpawns.Clear();
                    data.enemySpawns.Clear();
                    EditorUtility.SetDirty(map);
                }
            }

            if (GUILayout.Button("Clear spawns"))
            {
                Undo.RecordObject(map, "Clear Spawns");
                data.playerSpawns.Clear();
                data.enemySpawns.Clear();
                EditorUtility.SetDirty(map);
            }
        }

        // Every painted tile plus one ring of empty hexes around them, so you can grow the board.
        private static List<Vector2Int> DisplayPositions(BoardMapData data)
        {
            int radius = DefaultRadius;
            foreach (BoardMapTile tile in data.tiles)
            {
                if (tile != null)
                    radius = Mathf.Max(radius, DistanceFromOrigin(tile.position));
            }

            return HexGridManager.HexesInRadius(radius + 1);
        }

        private static int DistanceFromOrigin(Vector2Int position)
        {
            int rowParity = Mathf.Abs(position.y % 2);
            int q = position.x - (position.y - rowParity) / 2;
            int r = position.y;
            int s = -q - r;
            return Mathf.Max(Mathf.Abs(q), Mathf.Abs(r), Mathf.Abs(s));
        }

        private static BoardColorScheme ActiveScheme(BoardMapData data)
        {
            return data.colors != null && data.colors.enabled ? data.colors : null;
        }

        private static Color TileColor(BoardMapData data, BoardMapTile tile)
        {
            BoardColorScheme scheme = ActiveScheme(data);

            if (tile.kind == BoardMapTileKind.Wall)
                return scheme != null ? scheme.wallColor : WallColor;

            Color color;
            if (scheme != null)
            {
                // With random heights the real height is unknown, so preview the middle color.
                color = scheme.GetHeightColor(data.useNoiseHeights ? 1 : tile.height);
            }
            else
            {
                color = data.useNoiseHeights
                    ? NoiseFloorColor
                    : HeightColors[Mathf.Clamp(tile.height, 0, HeightColors.Length - 1)];
            }

            color.a = 1f;

            if (!string.IsNullOrEmpty(tile.tileId) &&
                tile.tileId != BoardMapData.DefaultTileId &&
                TileData.tiles.TryGetValue(tile.tileId, out TileEntry entry))
            {
                color = Color.Lerp(color, entry.color.ToColor(), 0.6f);
            }

            return color;
        }

        private static string[] PaintableTileIds()
        {
            return TileData.tiles.Keys
                .Where(id => id != HexGridManager.WallTileId)
                .OrderBy(id => id == BoardMapData.DefaultTileId ? 0 : 1)
                .ThenBy(id => id)
                .ToArray();
        }

        // Pointy-top hex, matching the in-game layout. The first corner is repeated to close the outline.
        private static Vector3[] HexCorners(Vector2 center, float radius)
        {
            Vector3[] corners = new Vector3[7];
            for (int i = 0; i < 6; i++)
            {
                float angle = Mathf.Deg2Rad * (30f + 60f * i);
                corners[i] = new Vector3(
                    center.x + radius * Mathf.Cos(angle),
                    center.y + radius * Mathf.Sin(angle),
                    0f);
            }

            corners[6] = corners[0];
            return corners;
        }
    }
}
