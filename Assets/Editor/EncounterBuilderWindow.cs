using System;
using System.Collections.Generic;
using System.Linq;
using Entities.Enemies;
using Grid;
using ScriptableObjects;
using Types.Passives;
using UnityEditor;
using UnityEngine;

namespace GridRoguelike.EditorTools
{
    // Build encounters by clicking enemies instead of filling in lists. Enemy tiles come from the
    // enemies database; the encounter's type follows its toughest enemy unless you pick one; and
    // each board shows where this encounter's enemies would start on it. Saves straight into the
    // encounter database, either as a new encounter or over the one you loaded.
    public class EncounterBuilderWindow : EditorWindow
    {
        private struct EnemyInfo
        {
            public string Name;
            public EnemyType Type;
            public Sprite Icon;
        }

        private const int NewEncounter = -1;
        private static readonly EnemyType[] EnemyTypes = (EnemyType[])Enum.GetValues(typeof(EnemyType));

        private static readonly Vector2 EnemyTileSize = new Vector2(76f, 84f);
        private static readonly Vector2 RosterTileSize = new Vector2(76f, 104f);
        private static readonly Vector2 BoardTileSize = new Vector2(156f, 170f);
        private const float TileSpacing = 6f;

        private static readonly Color FloorColor = new Color(0.45f, 0.53f, 0.6f);
        private static readonly Color[] HeightColors =
        {
            new Color(0.33f, 0.41f, 0.49f),
            new Color(0.47f, 0.56f, 0.64f),
            new Color(0.63f, 0.72f, 0.79f)
        };
        private static readonly Color WallColor = new Color(0.12f, 0.12f, 0.14f);
        private static readonly Color PlayerSpawnColor = new Color(0.35f, 0.75f, 1f);
        private static readonly Color OpenSpawnColor = new Color(1f, 0.4f, 0.35f);
        private static readonly Color SelectedColor = new Color(0.3f, 0.6f, 1f);

        // Serialized so the encounter you're building survives a script reload.
        [SerializeField] private EncounterDatabase _database;
        [SerializeField] private int _editingIndex = NewEncounter;
        [SerializeField] private List<string> _roster = new List<string>();
        [SerializeField] private EnemyType _type = EnemyType.Normal;
        [SerializeField] private bool _typeChosen;
        [SerializeField] private float _difficultyMin;
        [SerializeField] private float _difficultyMax;
        [SerializeField] private int _turnsLeft = 5;
        [SerializeField] private List<string> _passives = new List<string>();
        [SerializeField] private List<BoardMap> _maps = new List<BoardMap>();
        [SerializeField] private bool _dirty;

        private Vector2 _scroll;
        private List<(string message, MessageType type)> _checks;
        private List<EnemyInfo> _enemies = new List<EnemyInfo>();
        private List<BoardMap> _allMaps = new List<BoardMap>();
        private List<string> _allPassives = new List<string>();
        private int _databaseCount;

        private GUIStyle _tileNameStyle;
        private GUIStyle _initialsStyle;
        private GUIStyle _badgeStyle;
        private GUIStyle _sectionStyle;
        private GUIStyle _spawnLabelStyle;

        [MenuItem("Tools/Encounter Builder")]
        public static void OpenFromMenu()
        {
            Open(null, NewEncounter);
        }

        // Opens the builder on a database, either on a new encounter or on the one at encounterIndex.
        public static void Open(EncounterDatabase database, int encounterIndex)
        {
            EncounterBuilderWindow window = GetWindow<EncounterBuilderWindow>();
            window.titleContent = new GUIContent("Encounter Builder");
            window.minSize = new Vector2(380f, 480f);
            window.LoadCatalog();

            if (database != null && database != window._database && window.ConfirmDiscard())
                window._database = database;
            window.EnsureDatabase();

            if (encounterIndex == NewEncounter)
            {
                if (window._editingIndex != NewEncounter && window.ConfirmDiscard())
                    window.StartNew();
            }
            else if (window.ConfirmDiscard())
            {
                window.LoadEncounter(encounterIndex);
            }

            window.Show();
            window.Focus();
        }

        private void OnEnable()
        {
            wantsMouseMove = true;
            LoadCatalog();
            EnsureDatabase();
        }

        private void OnFocus()
        {
            // Pick up enemies, boards or passives added since the window was last used.
            LoadCatalog();
        }

        // ---------- Loading ----------

        private void LoadCatalog()
        {
            _enemies = new List<EnemyInfo>();
            HashSet<string> seen = new HashSet<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(EnemiesData)))
            {
                EnemiesData database = AssetDatabase.LoadAssetAtPath<EnemiesData>(AssetDatabase.GUIDToAssetPath(guid));
                SerializedProperty entries = database != null ? new SerializedObject(database).FindProperty("enemies") : null;
                if (entries == null)
                    continue;

                for (int i = 0; i < entries.arraySize; i++)
                {
                    SerializedProperty entry = entries.GetArrayElementAtIndex(i);
                    string name = entry.FindPropertyRelative("enemyName").stringValue;
                    if (string.IsNullOrEmpty(name) || !seen.Add(name))
                        continue;

                    _enemies.Add(new EnemyInfo
                    {
                        Name = name,
                        Type = (EnemyType)entry.FindPropertyRelative("enemyType").intValue,
                        Icon = entry.FindPropertyRelative("enemyIconPrefab").objectReferenceValue as Sprite
                    });
                }
            }

            _allMaps = AssetDatabase.FindAssets("t:" + nameof(BoardMap))
                .Select(guid => AssetDatabase.LoadAssetAtPath<BoardMap>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(map => map != null)
                .OrderBy(map => map.name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            _allPassives = PassiveData.Names.OrderBy(name => name).ToList();
        }

        private void EnsureDatabase()
        {
            string[] guids = AssetDatabase.FindAssets("t:" + nameof(EncounterDatabase));
            _databaseCount = guids.Length;
            if (_database == null && guids.Length > 0)
                _database = AssetDatabase.LoadAssetAtPath<EncounterDatabase>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        private SerializedProperty GetEncounters(out SerializedObject serializedDatabase)
        {
            serializedDatabase = _database != null ? new SerializedObject(_database) : null;
            return serializedDatabase?.FindProperty("encounters");
        }

        private void StartNew()
        {
            // Keeps difficulty, turns, passives and boards, so making several similar encounters is quick.
            _editingIndex = NewEncounter;
            _roster.Clear();
            _typeChosen = false;
            _type = AutoType();
            _dirty = false;
            GUI.FocusControl(null);
        }

        private void LoadEncounter(int index)
        {
            SerializedProperty encounters = GetEncounters(out _);
            if (encounters == null || index < 0 || index >= encounters.arraySize)
            {
                StartNew();
                return;
            }

            SerializedProperty encounter = encounters.GetArrayElementAtIndex(index);
            _editingIndex = index;
            _roster = DataInspectorKit.ReadStrings(encounter.FindPropertyRelative("enemies"));
            _type = (EnemyType)encounter.FindPropertyRelative("EncounterType").intValue;
            _typeChosen = _type != AutoType();
            _difficultyMin = encounter.FindPropertyRelative("DifficultyMin").floatValue;
            _difficultyMax = encounter.FindPropertyRelative("DifficultyMax").floatValue;
            _turnsLeft = encounter.FindPropertyRelative("TurnsLeft").intValue;
            _passives = DataInspectorKit.ReadStrings(encounter.FindPropertyRelative("environmentPassives"));

            _maps = new List<BoardMap>();
            SerializedProperty maps = encounter.FindPropertyRelative("maps");
            for (int i = 0; i < maps.arraySize; i++)
            {
                if (maps.GetArrayElementAtIndex(i).objectReferenceValue is BoardMap map)
                    _maps.Add(map);
            }

            _dirty = false;
            GUI.FocusControl(null);
        }

        private bool ConfirmDiscard()
        {
            return !_dirty || EditorUtility.DisplayDialog("Discard changes?",
                "The encounter in the builder has changes that aren't saved.", "Discard", "Keep editing");
        }

        private void MarkDirty()
        {
            _dirty = true;
            if (!_typeChosen)
                _type = AutoType();
        }

        // The toughest type among the roster's enemies, so a roster with a Boss in it is a Boss encounter.
        private EnemyType AutoType()
        {
            EnemyType toughest = EnemyType.Normal;
            foreach (string name in _roster)
            {
                EnemyInfo? info = FindEnemy(name);
                if (info.HasValue && info.Value.Type > toughest)
                    toughest = info.Value.Type;
            }

            return toughest;
        }

        private EnemyInfo? FindEnemy(string name)
        {
            foreach (EnemyInfo enemy in _enemies)
            {
                if (enemy.Name == name)
                    return enemy;
            }

            return null;
        }

        // ---------- GUI ----------

        private void OnGUI()
        {
            EnsureStyles();
            if (Event.current.type == EventType.MouseMove)
                Repaint();

            DrawHeader();
            if (_database == null)
                return;

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            DrawSection("Enemies", "click to add · right-click to remove one");
            DrawPalette();
            DrawSection("Encounter", _roster.Count == 0 ? "empty" : _roster.Count + (_roster.Count == 1 ? " enemy" : " enemies"));
            DrawRoster();
            DrawSection("Settings", null);
            DrawSettings();
            DrawSection("Boards", _maps.Count == 0 ? "none picked, so it uses the default board" : _maps.Count + " picked");
            DrawBoards();
            EditorGUILayout.Space(8);
            EditorGUILayout.EndScrollView();

            DrawFooter();
        }

        private void DrawHeader()
        {
            SerializedProperty encounters = GetEncounters(out _);

            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            if (encounters != null)
            {
                List<string> labels = new List<string> { "New encounter" };
                for (int i = 0; i < encounters.arraySize; i++)
                {
                    SerializedProperty encounter = encounters.GetArrayElementAtIndex(i);
                    EnemyType type = (EnemyType)encounter.FindPropertyRelative("EncounterType").intValue;
                    List<string> enemies = DataInspectorKit.ReadStrings(encounter.FindPropertyRelative("enemies"));
                    // The slash makes the popup group encounters into a submenu per type.
                    labels.Add(type + "/" + (i + 1) + ". " + (enemies.Count == 0 ? "No enemies" : DataInspectorKit.CountNames(enemies)));
                }

                int selected = Mathf.Clamp(_editingIndex + 1, 0, labels.Count - 1);
                int picked = EditorGUILayout.Popup(selected, labels.ToArray(), EditorStyles.toolbarPopup, GUILayout.MinWidth(200f));
                if (picked != selected && ConfirmDiscard())
                {
                    if (picked == 0)
                        StartNew();
                    else
                        LoadEncounter(picked - 1);
                    RestartGUI();
                }
            }

            GUILayout.FlexibleSpace();
            if (_dirty)
                GUILayout.Label("Unsaved", EditorStyles.miniLabel);
            if (GUILayout.Button(new GUIContent("New", "Start a new encounter, keeping these settings and boards."),
                    EditorStyles.toolbarButton) && ConfirmDiscard())
            {
                StartNew();
                RestartGUI();
            }

            EditorGUILayout.EndHorizontal();

            if (_database == null || _databaseCount > 1)
            {
                EditorGUI.BeginChangeCheck();
                EncounterDatabase database = (EncounterDatabase)EditorGUILayout.ObjectField(
                    "Database", _database, typeof(EncounterDatabase), false);
                if (EditorGUI.EndChangeCheck() && ConfirmDiscard())
                {
                    _database = database;
                    StartNew();
                }

                if (_database == null)
                    EditorGUILayout.HelpBox("No encounter database found. Make one with Create > Game > Encounters Database.",
                        MessageType.Warning);
            }
        }

        private void DrawSection(string title, string detail)
        {
            EditorGUILayout.Space(8);
            Rect rect = EditorGUILayout.GetControlRect(false, 20f);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), new Color(0.5f, 0.5f, 0.5f, 0.35f));
            GUI.Label(rect, string.IsNullOrEmpty(detail) ? title : title + "   " + DataInspectorKit.Gray(detail), _sectionStyle);
            EditorGUILayout.Space(4);
        }

        // ---------- Enemy palette ----------

        private void DrawPalette()
        {
            if (_enemies.Count == 0)
            {
                EditorGUILayout.HelpBox("No enemies found. Add some to the enemies database first.", MessageType.Info);
                return;
            }

            List<EnemyInfo> ordered = _enemies.OrderBy(enemy => enemy.Type).ThenBy(enemy => enemy.Name).ToList();
            DrawTileGrid(ordered.Count, EnemyTileSize, (rect, i) => DrawEnemyTile(rect, ordered[i]));
        }

        // Enemies in the encounter light up in their type color with an outline and a count; the
        // rest are grayed out, so you can see what's in the encounter at a glance.
        private void DrawEnemyTile(Rect rect, EnemyInfo enemy)
        {
            Event current = Event.current;
            bool hovered = rect.Contains(current.mousePosition);
            Color typeColor = DataInspectorKit.EnemyTypeColor(enemy.Type);
            int inRoster = _roster.Count(name => name == enemy.Name);
            bool included = inRoster > 0;

            if (current.type == EventType.Repaint)
            {
                if (included)
                {
                    EditorGUI.DrawRect(rect, new Color(typeColor.r, typeColor.g, typeColor.b, hovered ? 0.55f : 0.42f));
                    DrawOutline(rect, typeColor, 2f);
                }
                else
                {
                    EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, hovered ? 0.2f : 0.1f));
                    EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 3f), Muted(typeColor));
                }
            }

            // Gray out everything but the tile background when the enemy isn't in the encounter.
            Color previousColor = GUI.color;
            if (!included)
                GUI.color = new Color(1f, 1f, 1f, hovered ? 0.8f : 0.5f);

            DrawEnemyFace(new Rect(rect.x + (rect.width - 44f) / 2f, rect.y + 9f, 44f, 44f), enemy.Name, enemy.Icon,
                included ? typeColor : Muted(typeColor));
            GUI.Label(new Rect(rect.x + 2f, rect.y + 56f, rect.width - 4f, 16f), enemy.Name, _tileNameStyle);
            if (enemy.Type != EnemyType.Normal)
                GUI.Label(new Rect(rect.x + 2f, rect.y + 69f, rect.width - 4f, 12f), enemy.Type.ToString(), EditorStyles.centeredGreyMiniLabel);

            GUI.color = previousColor;

            if (included)
                GUI.Label(new Rect(rect.xMax - 26f, rect.y + 5f, 22f, 16f), "×" + inRoster, _badgeStyle);

            if (current.type == EventType.MouseDown && hovered)
            {
                bool changed = false;
                if (current.button == 0)
                {
                    _roster.Add(enemy.Name);
                    changed = true;
                }
                else if (current.button == 1 && inRoster > 0)
                {
                    _roster.RemoveAt(_roster.LastIndexOf(enemy.Name));
                    changed = true;
                }

                current.Use();
                if (changed)
                {
                    MarkDirty();
                    RestartGUI();
                }
            }

            if (hovered)
                GUI.Label(rect, new GUIContent("", "Click to add " + enemy.Name + ". Right-click to remove one."));
        }

        // The enemy's icon if it has one, otherwise its initials on its type color.
        private void DrawEnemyFace(Rect rect, string name, Sprite icon, Color typeColor)
        {
            if (icon != null)
            {
                DataInspectorKit.DrawSprite(rect, icon);
                return;
            }

            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(rect, typeColor);
            GUI.Label(rect, Initials(name), _initialsStyle);
        }

        // The type color pulled most of the way to gray.
        private static Color Muted(Color color)
        {
            float gray = color.grayscale;
            return Color.Lerp(color, new Color(gray, gray, gray), 0.7f);
        }

        private static string Initials(string name)
        {
            if (string.IsNullOrEmpty(name))
                return "?";

            string[] words = name.Split(new[] { ' ', '_', '-' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 1)
                return (words[0].Substring(0, 1) + words[1].Substring(0, 1)).ToUpperInvariant();

            return name.Length > 1 ? name.Substring(0, 1).ToUpperInvariant() + name.Substring(1, 1) : name.ToUpperInvariant();
        }

        // ---------- Roster ----------

        private void DrawRoster()
        {
            if (_roster.Count == 0)
            {
                EditorGUILayout.HelpBox("Click enemies above to add them. Order matters on boards that place enemies in order.",
                    MessageType.None);
                return;
            }

            DrawTileGrid(_roster.Count, RosterTileSize, DrawRosterTile);

            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(DataInspectorKit.CountNames(_roster), EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Clear", EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
            {
                _roster.Clear();
                MarkDirty();
                RestartGUI();
            }

            EditorGUILayout.EndHorizontal();
        }

        private void DrawRosterTile(Rect rect, int index)
        {
            string name = _roster[index];
            EnemyInfo? info = FindEnemy(name);
            Color typeColor = info.HasValue ? DataInspectorKit.EnemyTypeColor(info.Value.Type) : DataInspectorKit.ProblemColor;

            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(rect, new Color(0f, 0f, 0f, 0.1f));
                EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 3f), typeColor);
            }

            GUI.Label(new Rect(rect.x + 4f, rect.y + 5f, 24f, 14f), (index + 1).ToString(), EditorStyles.miniBoldLabel);
            DrawEnemyFace(new Rect(rect.x + (rect.width - 40f) / 2f, rect.y + 10f, 40f, 40f), name,
                info?.Icon, typeColor);
            GUI.Label(new Rect(rect.x + 2f, rect.y + 52f, rect.width - 4f, 16f),
                info.HasValue ? name : name + " (missing)", _tileNameStyle);

            // Move earlier, remove, move later.
            float buttonWidth = (rect.width - 8f) / 3f;
            float y = rect.yMax - 22f;
            using (new EditorGUI.DisabledScope(index == 0))
            {
                if (GUI.Button(new Rect(rect.x + 4f, y, buttonWidth, 18f), new GUIContent("<", "Move earlier"), EditorStyles.miniButtonLeft))
                    MoveRosterEntry(index, index - 1);
            }

            if (GUI.Button(new Rect(rect.x + 4f + buttonWidth, y, buttonWidth, 18f), new GUIContent("×", "Remove"), EditorStyles.miniButtonMid))
            {
                _roster.RemoveAt(index);
                MarkDirty();
                RestartGUI();
            }

            using (new EditorGUI.DisabledScope(index == _roster.Count - 1))
            {
                if (GUI.Button(new Rect(rect.x + 4f + buttonWidth * 2f, y, buttonWidth, 18f), new GUIContent(">", "Move later"), EditorStyles.miniButtonRight))
                    MoveRosterEntry(index, index + 1);
            }
        }

        private void MoveRosterEntry(int from, int to)
        {
            string name = _roster[from];
            _roster.RemoveAt(from);
            _roster.Insert(to, name);
            MarkDirty();
            RestartGUI();
        }

        // Ends this GUI pass after a change that adds or removes controls (like a roster tile or a
        // footer warning); the next pass lays the window out again with the change in place.
        private void RestartGUI()
        {
            Repaint();
            GUIUtility.ExitGUI();
        }

        // ---------- Settings ----------

        private void DrawSettings()
        {
            EditorGUI.BeginChangeCheck();

            EditorGUILayout.BeginHorizontal();
            EnemyType type = (EnemyType)EditorGUILayout.EnumPopup(new GUIContent("Type",
                "Which map nodes can pick this encounter. Follows the toughest enemy until you pick one."), _type);
            if (type != _type)
            {
                _type = type;
                _typeChosen = true;
            }

            if (_typeChosen)
            {
                if (GUILayout.Button(new GUIContent("Auto", "Follow the toughest enemy again."), EditorStyles.miniButton, GUILayout.Width(44f)))
                {
                    _typeChosen = false;
                    _type = AutoType();
                }
            }
            else
            {
                GUILayout.Label("auto", EditorStyles.centeredGreyMiniLabel, GUILayout.Width(44f));
            }

            EditorGUILayout.EndHorizontal();

            Rect row = EditorGUILayout.GetControlRect();
            row = EditorGUI.PrefixLabel(row, new GUIContent("Difficulty",
                "This encounter can be picked when the encounter difficulty is within this range."));
            float fieldWidth = (row.width - 16f) / 2f;
            _difficultyMin = EditorGUI.FloatField(new Rect(row.x, row.y, fieldWidth, row.height), _difficultyMin);
            GUI.Label(new Rect(row.x + fieldWidth, row.y, 16f, row.height), "–", EditorStyles.centeredGreyMiniLabel);
            _difficultyMax = EditorGUI.FloatField(new Rect(row.x + fieldWidth + 16f, row.y, fieldWidth, row.height), _difficultyMax);

            _turnsLeft = Mathf.Max(1, EditorGUILayout.IntField("Turns Left", _turnsLeft));

            if (_allPassives.Count > 0)
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.PrefixLabel("Passives");
                foreach (string passive in _allPassives)
                {
                    bool on = _passives.Contains(passive);
                    bool now = GUILayout.Toggle(on, passive, EditorStyles.miniButton, GUILayout.ExpandWidth(false));
                    if (now == on)
                        continue;

                    if (now)
                        _passives.Add(passive);
                    else
                        _passives.Remove(passive);
                }

                GUILayout.FlexibleSpace();
                EditorGUILayout.EndHorizontal();
            }

            if (EditorGUI.EndChangeCheck())
                _dirty = true;
        }

        // ---------- Boards ----------

        private void DrawBoards()
        {
            if (_allMaps.Count == 0)
            {
                EditorGUILayout.HelpBox("No boards yet. Make one with Create > Game > Board Map.", MessageType.None);
                return;
            }

            DrawTileGrid(_allMaps.Count, BoardTileSize, (rect, i) => DrawBoardTile(rect, _allMaps[i]));
        }

        private void DrawBoardTile(Rect rect, BoardMap map)
        {
            Event current = Event.current;
            bool selected = _maps.Contains(map);
            bool hovered = rect.Contains(current.mousePosition);
            float lineHeight = 14f;

            if (current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(rect, selected ? new Color(SelectedColor.r, SelectedColor.g, SelectedColor.b, 0.22f)
                    : new Color(0f, 0f, 0f, hovered ? 0.16f : 0.08f));
                if (selected)
                    DrawOutline(rect, SelectedColor, 2f);
            }

            Rect preview = new Rect(rect.x + 6f, rect.y + 6f, rect.width - 12f, rect.height - 12f - lineHeight * 2f);
            DrawBoardPreview(preview, map.data);

            GUI.Label(new Rect(rect.x + 4f, preview.yMax + 2f, rect.width - 8f, lineHeight), map.name, _tileNameStyle);
            GUI.Label(new Rect(rect.x + 4f, preview.yMax + 2f + lineHeight, rect.width - 8f, lineHeight),
                SpawnNote(map.data), EditorStyles.centeredGreyMiniLabel);

            if (current.type == EventType.MouseDown && current.button == 0 && hovered)
            {
                if (selected)
                    _maps.Remove(map);
                else
                    _maps.Add(map);

                _dirty = true;
                current.Use();
            }

            if (hovered)
                GUI.Label(rect, new GUIContent("", selected ? "Click to stop using this board." : "Click to use this board."));
        }

        private string SpawnNote(BoardMapData data)
        {
            int spawns = data?.enemySpawns?.Count ?? 0;
            if (spawns == 0)
                return "enemies start near player";

            string note = spawns + (spawns == 1 ? " spawn" : " spawns") + (data.enemySpawnsInOrder ? ", in order" : "");
            int extra = _roster.Count - spawns;
            return extra > 0 ? note + " · " + extra + " near player" : note;
        }

        // The board with this encounter's enemies on its painted spawns. On in-order boards each
        // spawn shows the enemy that will start there; otherwise enemies are shuffled across them.
        private void DrawBoardPreview(Rect rect, BoardMapData data)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            List<BoardMapTile> tiles = data?.tiles?.Where(tile => tile != null).ToList();
            if (tiles == null || tiles.Count == 0)
            {
                GUI.Label(rect, "Empty board", EditorStyles.centeredGreyMiniLabel);
                return;
            }

            List<Vector2> centers = tiles.Select(tile => HexGridManager.GetHexCenter(tile.position.x, tile.position.y)).ToList();
            float minX = centers.Min(center => center.x);
            float maxX = centers.Max(center => center.x);
            float minY = centers.Min(center => center.y);
            float maxY = centers.Max(center => center.y);

            // GetHexCenter lays out hexes that are 1 unit from top point to bottom point.
            float hexWidth = Mathf.Sqrt(3f) / 2f;
            float spanX = maxX - minX + hexWidth;
            float spanY = maxY - minY + 1f;
            float pixelsPerUnit = Mathf.Min(rect.width / spanX, rect.height / spanY);
            float offsetX = rect.x + (rect.width - spanX * pixelsPerUnit) / 2f;
            float offsetY = rect.y + (rect.height - spanY * pixelsPerUnit) / 2f;
            float radius = 0.5f * pixelsPerUnit;

            Vector2 ToScreen(Vector2Int position)
            {
                Vector2 center = HexGridManager.GetHexCenter(position.x, position.y);
                return new Vector2(
                    offsetX + (center.x - minX + hexWidth / 2f) * pixelsPerUnit,
                    // Flip y: rows go up in the game but down in the editor.
                    offsetY + (maxY - center.y + 0.5f) * pixelsPerUnit);
            }

            foreach (BoardMapTile tile in tiles)
            {
                Handles.color = tile.kind == BoardMapTileKind.Wall ? WallColor
                    : data.useNoiseHeights ? FloorColor
                    : HeightColors[Mathf.Clamp(tile.height, 0, HeightColors.Length - 1)];
                Handles.DrawAAConvexPolygon(HexCorners(ToScreen(tile.position), radius - 0.5f));
            }

            Handles.color = PlayerSpawnColor;
            foreach (Vector2Int spawn in data.playerSpawns)
                Handles.DrawAAConvexPolygon(HexCorners(ToScreen(spawn), radius * 0.55f));

            for (int i = 0; i < data.enemySpawns.Count; i++)
            {
                Vector2 center = ToScreen(data.enemySpawns[i]);
                string enemy = data.enemySpawnsInOrder && i < _roster.Count ? _roster[i] : null;
                EnemyInfo? info = enemy != null ? FindEnemy(enemy) : null;

                Handles.color = info.HasValue ? DataInspectorKit.EnemyTypeColor(info.Value.Type) : OpenSpawnColor;
                Handles.DrawAAConvexPolygon(HexCorners(center, radius * 0.7f));

                if (enemy != null && radius >= 6f)
                {
                    _spawnLabelStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(radius * 0.8f), 7, 12);
                    GUI.Label(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), Initials(enemy), _spawnLabelStyle);
                }
            }
        }

        // Pointy-top hex, matching the in-game layout.
        private static Vector3[] HexCorners(Vector2 center, float radius)
        {
            Vector3[] corners = new Vector3[6];
            for (int i = 0; i < 6; i++)
            {
                float angle = Mathf.Deg2Rad * (30f + 60f * i);
                corners[i] = new Vector3(center.x + radius * Mathf.Cos(angle), center.y + radius * Mathf.Sin(angle), 0f);
            }

            return corners;
        }

        private static void DrawOutline(Rect rect, Color color, float width)
        {
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, width), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - width, rect.width, width), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, width, rect.height), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - width, rect.y, width, rect.height), color);
        }

        // ---------- Saving ----------

        private void DrawFooter()
        {
            // Worked out once per layout pass so a change mid-event can't add or remove a warning
            // between the layout pass and the events that follow it.
            if (Event.current.type == EventType.Layout || _checks == null)
                _checks = GetChecks();

            List<(string message, MessageType type)> checks = _checks;
            bool blocked = checks.Any(check => check.type == MessageType.Error);

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            foreach ((string message, MessageType type) in checks)
                EditorGUILayout.HelpBox(message, type);

            string summary = _roster.Count == 0 ? "No enemies yet" : DataInspectorKit.CountNames(_roster);
            GUILayout.Label("<b>" + _type + "</b>  " + summary + "  " +
                            DataInspectorKit.Gray("difficulty " + _difficultyMin.ToString("0.##") + "–" +
                                                  _difficultyMax.ToString("0.##") + " · " + _turnsLeft + " turns"),
                DataInspectorKit.RichLabel);

            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(blocked))
            {
                if (_editingIndex == NewEncounter)
                {
                    if (GUILayout.Button("Add to database", GUILayout.Height(26f)))
                        Save(asNew: true);
                }
                else
                {
                    if (GUILayout.Button("Save changes to #" + (_editingIndex + 1), GUILayout.Height(26f)))
                        Save(asNew: false);
                    if (GUILayout.Button("Save as new", GUILayout.Height(26f), GUILayout.Width(100f)))
                        Save(asNew: true);
                }
            }

            if (_editingIndex != NewEncounter)
            {
                using (new EditorGUI.DisabledScope(!_dirty))
                {
                    if (GUILayout.Button(new GUIContent("Revert", "Reload the saved encounter."), GUILayout.Height(26f), GUILayout.Width(60f)))
                    {
                        LoadEncounter(_editingIndex);
                        RestartGUI();
                    }
                }
            }

            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        private List<(string message, MessageType type)> GetChecks()
        {
            List<(string message, MessageType type)> checks = new List<(string message, MessageType type)>();

            if (_roster.Count == 0)
                checks.Add(("Add at least one enemy.", MessageType.Error));

            if (_difficultyMin > _difficultyMax)
                checks.Add(("Difficulty min is above max, so this encounter could never be picked.", MessageType.Error));

            List<string> missing = _roster.Where(name => !FindEnemy(name).HasValue).Distinct().ToList();
            if (missing.Count > 0)
                checks.Add(("Not in the enemies database: " + string.Join(", ", missing) + ".", MessageType.Warning));

            int duplicate = FindDuplicate();
            if (duplicate >= 0)
                checks.Add(("Encounter #" + (duplicate + 1) + " already has these enemies and type.", MessageType.Info));

            return checks;
        }

        // Another encounter with the same type and the same enemies (in any order), or -1.
        private int FindDuplicate()
        {
            SerializedProperty encounters = GetEncounters(out _);
            if (encounters == null || _roster.Count == 0)
                return -1;

            List<string> mine = _roster.OrderBy(name => name).ToList();
            for (int i = 0; i < encounters.arraySize; i++)
            {
                if (i == _editingIndex)
                    continue;

                SerializedProperty encounter = encounters.GetArrayElementAtIndex(i);
                if ((EnemyType)encounter.FindPropertyRelative("EncounterType").intValue != _type)
                    continue;

                List<string> theirs = DataInspectorKit.ReadStrings(encounter.FindPropertyRelative("enemies")).OrderBy(name => name).ToList();
                if (theirs.SequenceEqual(mine))
                    return i;
            }

            return -1;
        }

        private void Save(bool asNew)
        {
            SerializedProperty encounters = GetEncounters(out SerializedObject serializedDatabase);
            if (encounters == null)
                return;

            int index = _editingIndex;
            if (asNew || index < 0 || index >= encounters.arraySize)
            {
                index = encounters.arraySize;
                encounters.InsertArrayElementAtIndex(index);

                // Inserting copies the last encounter, so clear what the builder doesn't set.
                SerializedProperty fresh = encounters.GetArrayElementAtIndex(index);
                fresh.FindPropertyRelative("rewards").ClearArray();
                fresh.FindPropertyRelative("PerlinNoiseSeed").intValue = 0;
            }

            SerializedProperty encounter = encounters.GetArrayElementAtIndex(index);
            encounter.FindPropertyRelative("EncounterType").intValue = (int)_type;
            encounter.FindPropertyRelative("DifficultyMin").floatValue = _difficultyMin;
            encounter.FindPropertyRelative("DifficultyMax").floatValue = _difficultyMax;
            encounter.FindPropertyRelative("TurnsLeft").intValue = _turnsLeft;
            WriteStrings(encounter.FindPropertyRelative("enemies"), _roster);
            WriteStrings(encounter.FindPropertyRelative("environmentPassives"), _passives);

            SerializedProperty maps = encounter.FindPropertyRelative("maps");
            maps.ClearArray();
            for (int i = 0; i < _maps.Count; i++)
            {
                maps.InsertArrayElementAtIndex(i);
                maps.GetArrayElementAtIndex(i).objectReferenceValue = _maps[i];
            }

            serializedDatabase.ApplyModifiedProperties();

            bool wasNew = index != _editingIndex;
            _editingIndex = index;
            _dirty = false;
            ShowNotification(new GUIContent(wasNew ? "Added encounter #" + (index + 1) : "Saved encounter #" + (index + 1)));

            // The footer swaps "Add to database" for the save buttons, so lay the window out again.
            RestartGUI();
        }

        private static void WriteStrings(SerializedProperty array, List<string> values)
        {
            array.ClearArray();
            for (int i = 0; i < values.Count; i++)
            {
                array.InsertArrayElementAtIndex(i);
                array.GetArrayElementAtIndex(i).stringValue = values[i];
            }
        }

        // ---------- Helpers ----------

        // Lays out count tiles of a fixed size, wrapping to the window's width.
        private void DrawTileGrid(int count, Vector2 tileSize, Action<Rect, int> drawTile)
        {
            // Layout needs the column count before it hands out rects, so work it out from the
            // window's width minus the scrollbar and margins.
            float available = position.width - 28f;
            int columns = Mathf.Max(1, Mathf.FloorToInt((available + TileSpacing) / (tileSize.x + TileSpacing)));

            for (int start = 0; start < count; start += columns)
            {
                Rect row = EditorGUILayout.GetControlRect(false, tileSize.y);
                for (int column = 0; column < columns && start + column < count; column++)
                    drawTile(new Rect(row.x + column * (tileSize.x + TileSpacing), row.y, tileSize.x, tileSize.y), start + column);

                EditorGUILayout.Space(TileSpacing);
            }
        }

        private void EnsureStyles()
        {
            if (_tileNameStyle != null)
                return;

            _tileNameStyle = new GUIStyle(EditorStyles.miniBoldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                clipping = TextClipping.Clip
            };
            _initialsStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 16,
                normal = { textColor = Color.white }
            };
            _badgeStyle = new GUIStyle(EditorStyles.miniBoldLabel)
            {
                alignment = TextAnchor.MiddleRight
            };
            _sectionStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                richText = true,
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft
            };
            _spawnLabelStyle = new GUIStyle(EditorStyles.miniBoldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white },
                padding = new RectOffset(0, 0, 0, 0)
            };
        }
    }
}
