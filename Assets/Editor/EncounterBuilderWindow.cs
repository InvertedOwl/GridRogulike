using System;
using System.Collections.Generic;
using System.Linq;
using Entities.Enemies;
using Grid;
using ScriptableObjects;
using Types.Passives;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace GridRoguelike.EditorTools
{
    // Build encounters by clicking enemies instead of filling in lists. Enemy tiles come from the
    // enemies database and show each character as the game draws it. The encounter's enemies line up
    // in spawn order and can be dragged to reorder. The encounter's type follows its toughest enemy
    // unless you pick one, and each board shows where this encounter's enemies would start on it.
    // Saves straight into the encounter database, either as a new encounter or over the one you loaded.
    public class EncounterBuilderWindow : EditorWindow
    {
        private sealed class EnemyInfo
        {
            public string Name;
            public EnemyType Type;
            public bool Neutral;
            public bool Ally;
            public int MaxHealth;
            public int MoveBudget;
            public EnemyBrainData Brain;
            public List<EnemyBrainRule> Rules;
            public Sprite Icon;
            public EnemiesData.EnemyEntry Entry;
            public EnemyRig Prefab;
            public EnemiesData Database;

            // Enemies and allies with a brain take a turn; neutrals and brainless ones just stand there.
            public bool Acts => !Neutral && Brain != null;

            // What the player has to beat: the fight is won once none of these are left.
            public bool IsFoe => !Neutral && !Ally;
        }

        private const int NewEncounter = -1;
        private static readonly EnemyType[] EnemyTypes = (EnemyType[])Enum.GetValues(typeof(EnemyType));
        private static readonly string[] PaletteGroups = EnemyTypes.Select(type => type.ToString()).Append("Neutral").Append("Ally").ToArray();
        private static readonly int NeutralGroup = EnemyTypes.Length;
        private static readonly int AllyGroup = EnemyTypes.Length + 1;

        private static readonly Vector2 EnemyTileSize = new Vector2(84f, 114f);
        private static readonly Vector2 RosterTileSize = new Vector2(84f, 114f);
        private static readonly Vector2 BoardTileSize = new Vector2(156f, 170f);
        private const float TileSpacing = 6f;
        private const float PortraitInset = 5f;
        private const int ThumbnailPixels = 160;

        private static readonly int RosterDragHint = "EncounterBuilderRosterDrag".GetHashCode();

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
        [SerializeField] private string _name = "";
        [SerializeField] private bool _startingCombat;
        [SerializeField] private float _difficultyMin;
        [SerializeField] private float _difficultyMax;
        [SerializeField] private List<TimedSpawn> _timedSpawns = new List<TimedSpawn>();
        [SerializeField] private List<string> _passives = new List<string>();
        [SerializeField] private List<BoardMap> _maps = new List<BoardMap>();
        [SerializeField] private bool _dirty;

        // Encounters you've moved away from (Back) and backed out of (Forward), like a browser.
        // NewEncounter in either list means the new-encounter draft.
        [SerializeField] private List<int> _back = new List<int>();
        [SerializeField] private List<int> _forward = new List<int>();
        [SerializeField] private bool _showList = true;
        [SerializeField] private string _listSearch = "";
        [SerializeField] private string _enemySearch = "";

        private const float ListWidth = 250f;
        private const int MaxHistory = 50;

        private Vector2 _scroll;
        private Vector2 _listScroll;
        private SearchField _listSearchField;
        private SearchField _enemySearchField;
        private int _lastDirtyCount = -1;
        private int _lastEnemiesDirtyCount = -1;
        private List<(string message, MessageType type)> _checks;
        private List<EnemiesData> _enemyDatabases = new List<EnemiesData>();
        private List<EnemyInfo> _enemies = new List<EnemyInfo>();
        private Dictionary<string, EnemyInfo> _enemyLookup = new Dictionary<string, EnemyInfo>();
        private List<BoardMap> _allMaps = new List<BoardMap>();
        private List<string> _allPassives = new List<string>();
        private int _databaseCount;

        private EnemyThumbnails _thumbnails;

        // Dragging a roster tile to reorder the encounter. A script reload restores a window's
        // private fields too, so these are kept out of that: a reload always ends a drag.
        private readonly List<Rect> _rosterRects = new List<Rect>();
        [NonSerialized] private int _pressedRoster = -1;
        [NonSerialized] private Vector2 _pressPosition;
        [NonSerialized] private bool _draggingRoster;

        // Same for the styles, so a reload builds every style again, including ones added since.
        [NonSerialized] private bool _stylesBuilt;
        private GUIStyle _tileNameStyle;
        private GUIStyle _initialsStyle;
        private GUIStyle _badgeStyle;
        private GUIStyle _sectionStyle;
        private GUIStyle _spawnLabelStyle;
        private GUIStyle _tileButtonStyle;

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
                window.SwitchDatabase(database);
            window.EnsureDatabase();

            // Asking for a new encounter while already drafting one keeps the draft.
            if (encounterIndex != NewEncounter || window._editingIndex != NewEncounter)
                window.NavigateTo(encounterIndex);

            window.Show();
            window.Focus();
        }

        private void OnEnable()
        {
            wantsMouseMove = true;
            _listSearchField = new SearchField();
            _enemySearchField = new SearchField();
            _thumbnails = new EnemyThumbnails(ThumbnailPixels);
            LoadCatalog();
            EnsureDatabase();
            Undo.undoRedoPerformed += Repaint;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= Repaint;

            _thumbnails?.Dispose();
            _thumbnails = null;
        }

        // Keeps the encounter list current while you edit the database in the inspector, and the
        // enemies current while you edit them in theirs.
        private void OnInspectorUpdate()
        {
            int enemiesDirtyCount = _enemyDatabases.Where(database => database != null)
                .Sum(database => EditorUtility.GetDirtyCount(database));
            if (enemiesDirtyCount != _lastEnemiesDirtyCount)
            {
                _lastEnemiesDirtyCount = enemiesDirtyCount;
                ReadEnemies();
                Repaint();
            }

            if (_database == null)
                return;

            int dirtyCount = EditorUtility.GetDirtyCount(_database);
            if (dirtyCount != _lastDirtyCount)
            {
                _lastDirtyCount = dirtyCount;
                Repaint();
            }
        }

        private void SwitchDatabase(EncounterDatabase database)
        {
            _database = database;
            _back.Clear();
            _forward.Clear();
            StartNew();
        }

        // ---------- Moving between encounters ----------

        // Opens another encounter (or the new-encounter draft), remembering this one for Back.
        // Returns false if nothing changed, including when you chose to keep unsaved changes.
        private bool NavigateTo(int index)
        {
            if (index == _editingIndex && index != NewEncounter)
                return false;
            if (!ConfirmDiscard())
                return false;

            Remember(_back, _editingIndex);
            _forward.Clear();
            Show(index);
            return true;
        }

        private bool GoBack()
        {
            if (_back.Count == 0 || !ConfirmDiscard())
                return false;

            int target = _back[_back.Count - 1];
            _back.RemoveAt(_back.Count - 1);
            Remember(_forward, _editingIndex);
            Show(target);
            return true;
        }

        private bool GoForward()
        {
            if (_forward.Count == 0 || !ConfirmDiscard())
                return false;

            int target = _forward[_forward.Count - 1];
            _forward.RemoveAt(_forward.Count - 1);
            Remember(_back, _editingIndex);
            Show(target);
            return true;
        }

        // Moves to the next or previous encounter in the list's order.
        private bool Step(int direction)
        {
            SerializedProperty encounters = GetEncounters(out _);
            if (encounters == null)
                return false;

            List<int> order = ListedEncounters(encounters);
            if (order.Count == 0)
                return false;

            int position = order.IndexOf(_editingIndex);
            int next = position < 0
                ? (direction > 0 ? 0 : order.Count - 1)
                : Mathf.Clamp(position + direction, 0, order.Count - 1);
            return NavigateTo(order[next]);
        }

        private void Show(int index)
        {
            if (index == NewEncounter)
                StartNew();
            else
                LoadEncounter(index);
        }

        private static void Remember(List<int> history, int index)
        {
            if (history.Count > 0 && history[history.Count - 1] == index)
                return;

            history.Add(index);
            if (history.Count > MaxHistory)
                history.RemoveAt(0);
        }

        private static string Describe(int index)
        {
            return index == NewEncounter ? "the new encounter" : "#" + (index + 1);
        }

        private void HandleKeyboard()
        {
            Event current = Event.current;
            // Leave arrow keys alone while a text or number field is being edited.
            if (current.type != EventType.KeyDown || GUIUtility.keyboardControl != 0 || _database == null)
                return;

            bool changed;
            if (current.alt && current.keyCode == KeyCode.LeftArrow)
                changed = GoBack();
            else if (current.alt && current.keyCode == KeyCode.RightArrow)
                changed = GoForward();
            else if (!current.alt && current.keyCode == KeyCode.UpArrow)
                changed = Step(-1);
            else if (!current.alt && current.keyCode == KeyCode.DownArrow)
                changed = Step(1);
            else
                return;

            current.Use();
            if (changed)
                RestartGUI();
        }

        private void OnFocus()
        {
            // Pick up enemies, boards or passives added since the window was last used.
            LoadCatalog();
        }

        // ---------- Loading ----------

        private void LoadCatalog()
        {
            _enemyDatabases = AssetDatabase.FindAssets("t:" + nameof(EnemiesData))
                .Select(guid => AssetDatabase.LoadAssetAtPath<EnemiesData>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(database => database != null)
                .ToList();
            ReadEnemies();

            _allMaps = AssetDatabase.FindAssets("t:" + nameof(BoardMap))
                .Select(guid => AssetDatabase.LoadAssetAtPath<BoardMap>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(map => map != null)
                .OrderBy(map => map.name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            _allPassives = PassiveData.Names.OrderBy(name => name).ToList();
        }

        // Every named enemy in the enemies databases. Where two share a name, the first one found wins.
        private void ReadEnemies()
        {
            _enemies = new List<EnemyInfo>();
            _enemyLookup = new Dictionary<string, EnemyInfo>();
            foreach (EnemiesData database in _enemyDatabases)
            {
                SerializedProperty entries = database != null ? new SerializedObject(database).FindProperty("enemies") : null;
                if (entries == null)
                    continue;

                for (int i = 0; i < entries.arraySize; i++)
                {
                    if (entries.GetArrayElementAtIndex(i).boxedValue is not EnemiesData.EnemyEntry entry ||
                        string.IsNullOrEmpty(entry.enemyName) || _enemyLookup.ContainsKey(entry.enemyName))
                    {
                        continue;
                    }

                    EnemyInfo info = new EnemyInfo
                    {
                        Name = entry.enemyName,
                        Type = entry.enemyType,
                        Neutral = entry.side == EnemiesData.Side.Neutral,
                        Ally = entry.side == EnemiesData.Side.Ally,
                        MaxHealth = entry.maxHealth,
                        MoveBudget = entry.moveBudget,
                        Brain = entry.brain,
                        Rules = EnemyBrainCatalog.RulesIn(entry.brain),
                        Icon = entry.enemyIconPrefab,
                        Entry = entry,
                        Prefab = database.BaseEnemyPrefab,
                        Database = database
                    };

                    _enemies.Add(info);
                    _enemyLookup[info.Name] = info;
                }
            }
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
            // Keeps difficulty, starting combat, passives and boards, so making several similar encounters is quick.
            // Timed spawns are enemies, so they go with the roster, and each encounter gets its own name.
            _editingIndex = NewEncounter;
            _roster.Clear();
            _timedSpawns.Clear();
            _name = "";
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
            _name = encounter.FindPropertyRelative("encounterName").stringValue ?? "";
            _startingCombat = encounter.FindPropertyRelative("startingCombat").boolValue;
            _roster = DataInspectorKit.ReadStrings(encounter.FindPropertyRelative("enemies"));
            _type = (EnemyType)encounter.FindPropertyRelative("EncounterType").intValue;
            _typeChosen = _type != AutoType();
            _difficultyMin = encounter.FindPropertyRelative("DifficultyMin").floatValue;
            _difficultyMax = encounter.FindPropertyRelative("DifficultyMax").floatValue;
            _timedSpawns = DataInspectorKit.ReadTimedSpawns(encounter.FindPropertyRelative("timedSpawns"));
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
        // Allies don't count: a Boss-type ally doesn't make the fight a Boss fight.
        private EnemyType AutoType()
        {
            EnemyType toughest = EnemyType.Normal;
            foreach (string name in _roster)
            {
                EnemyInfo info = FindEnemy(name);
                if (info != null && !info.Ally && info.Type > toughest)
                    toughest = info.Type;
            }

            return toughest;
        }

        private EnemyInfo FindEnemy(string name)
        {
            return name != null && _enemyLookup.TryGetValue(name, out EnemyInfo enemy) ? enemy : null;
        }

        // ---------- GUI ----------

        private void OnGUI()
        {
            EnsureStyles();
            HandleKeyboard();
            if (Event.current.type == EventType.MouseMove)
                Repaint();

            DrawHeader();
            if (_database == null)
                return;

            EditorGUILayout.BeginHorizontal();
            if (_showList)
            {
                DrawEncounterList();
                Rect divider = GUILayoutUtility.GetRect(1f, 1f, GUILayout.Width(1f), GUILayout.ExpandHeight(true));
                EditorGUI.DrawRect(divider, new Color(0f, 0f, 0f, 0.35f));
            }

            EditorGUILayout.BeginVertical();
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            DrawSection("Enemies", "click to add · right-click to remove one");
            DrawEnemies();
            DrawSection("Encounter", RosterHeadline());
            DrawRoster();
            DrawSection("Timed spawns", _timedSpawns.Count == 0
                ? "none, so no one joins partway through"
                : "arrive at the start of the player's turn, and the list repeats once the last one is in");
            DrawTimedSpawns();
            DrawSection("Settings", null);
            DrawSettings();
            DrawSection("Boards", _maps.Count == 0 ? "none picked, so it uses the default board" : _maps.Count + " picked");
            DrawBoards();
            EditorGUILayout.Space(8);
            EditorGUILayout.EndScrollView();

            DrawFooter();
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
        }

        private void DrawHeader()
        {
            SerializedProperty encounters = GetEncounters(out _);

            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            _showList = GUILayout.Toggle(_showList, new GUIContent("Encounters", "Show or hide the list of encounters."),
                EditorStyles.toolbarButton, GUILayout.ExpandWidth(false));

            using (new EditorGUI.DisabledScope(_back.Count == 0))
            {
                string tooltip = _back.Count > 0 ? "Back to " + Describe(_back[_back.Count - 1]) + " (Alt+Left)" : "Back (Alt+Left)";
                if (GUILayout.Button(DataInspectorKit.Icon("ArrowNavigationLeft", "<", tooltip), EditorStyles.toolbarButton,
                        GUILayout.Width(26f)) && GoBack())
                {
                    RestartGUI();
                }
            }

            using (new EditorGUI.DisabledScope(_forward.Count == 0))
            {
                string tooltip = _forward.Count > 0 ? "Forward to " + Describe(_forward[_forward.Count - 1]) + " (Alt+Right)" : "Forward (Alt+Right)";
                if (GUILayout.Button(DataInspectorKit.Icon("ArrowNavigationRight", ">", tooltip), EditorStyles.toolbarButton,
                        GUILayout.Width(26f)) && GoForward())
                {
                    RestartGUI();
                }
            }

            GUILayout.Space(6f);
            if (encounters != null && !_showList)
            {
                // With the list hidden, a dropdown picks encounters instead.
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
                int picked = EditorGUILayout.Popup(selected, labels.ToArray(), EditorStyles.toolbarPopup, GUILayout.MinWidth(160f));
                if (picked != selected && NavigateTo(picked - 1))
                    RestartGUI();
            }
            else
            {
                GUILayout.Label(_editingIndex == NewEncounter ? "New encounter" : "Editing #" + (_editingIndex + 1),
                    EditorStyles.miniBoldLabel);
            }

            GUILayout.FlexibleSpace();
            if (_dirty)
                GUILayout.Label("Unsaved", EditorStyles.miniLabel);
            if (GUILayout.Button(new GUIContent("New", "Start a new encounter, keeping these settings and boards."),
                    EditorStyles.toolbarButton) && NavigateTo(NewEncounter))
            {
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
                    SwitchDatabase(database);
                    RestartGUI();
                }

                if (_database == null)
                    EditorGUILayout.HelpBox("No encounter database found. Make one with Create > Game > Encounters Database.",
                        MessageType.Warning);
            }
        }

        // ---------- Encounter list ----------

        // Every encounter, grouped by type like the inspector. Click one to edit it; the one you're
        // editing is highlighted. Up and Down step through it when no field has focus.
        private void DrawEncounterList()
        {
            SerializedProperty encounters = GetEncounters(out _);

            EditorGUILayout.BeginVertical(GUILayout.Width(ListWidth));

            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            _listSearch = _listSearchField.OnToolbarGUI(_listSearch);
            EditorGUILayout.EndHorizontal();

            _listScroll = EditorGUILayout.BeginScrollView(_listScroll);

            Rect newRow = GUILayoutUtility.GetRect(10f, 26f, GUILayout.ExpandWidth(true));
            DrawListRow(newRow, _editingIndex == NewEncounter,
                "<b>+ New encounter</b>" + (_editingIndex == NewEncounter && _dirty ? "  " + DataInspectorKit.Gray("unsaved") : ""),
                null, null, false, NewEncounter);

            if (encounters != null)
            {
                List<int> listed = ListedEncounters(encounters);
                bool searching = !string.IsNullOrWhiteSpace(_listSearch);

                foreach (EnemyType type in EnemyTypes)
                {
                    List<int> ofType = listed.Where(index => EncounterTypeAt(encounters, index) == type).ToList();
                    int total = Enumerable.Range(0, encounters.arraySize).Count(index => EncounterTypeAt(encounters, index) == type);
                    if (searching && ofType.Count == 0)
                        continue;

                    EditorGUILayout.Space(4);
                    DataInspectorKit.DrawGroupHeader(type.ToString(), DataInspectorKit.EnemyTypeColor(type),
                        searching ? ofType.Count + " of " + total : total.ToString());

                    if (total == 0)
                        GUILayout.Label("None, so " + type + " nodes are skipped", DataInspectorKit.Hint);

                    foreach (int index in ofType)
                        DrawEncounterRow(encounters, index);
                }

                if (searching && listed.Count == 0)
                    GUILayout.Label("No encounters match", DataInspectorKit.Hint);
            }

            EditorGUILayout.Space(6);
            GUILayout.Label("Up/Down: next encounter · Alt+Left/Right: back/forward", DataInspectorKit.Hint);
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        private void DrawEncounterRow(SerializedProperty encounters, int index)
        {
            SerializedProperty encounter = encounters.GetArrayElementAtIndex(index);
            EnemyType type = EncounterTypeAt(encounters, index);
            List<string> enemies = DataInspectorKit.ReadStrings(encounter.FindPropertyRelative("enemies"));
            float min = encounter.FindPropertyRelative("DifficultyMin").floatValue;
            float max = encounter.FindPropertyRelative("DifficultyMax").floatValue;
            int maps = encounter.FindPropertyRelative("maps").arraySize;
            bool selected = index == _editingIndex;

            string name = encounter.FindPropertyRelative("encounterName").stringValue;
            string enemyText = enemies.Count == 0 ? "<i>No enemies</i>" : DataInspectorKit.CountNames(enemies);
            string title = "<b>" + (index + 1) + ".</b>  " +
                           (string.IsNullOrWhiteSpace(name) ? enemyText : "<b>" + name + "</b>  " + enemyText) +
                           (encounter.FindPropertyRelative("startingCombat").boolValue
                               ? "  " + DataInspectorKit.Gray("start")
                               : "") +
                           (selected && _dirty ? "  " + DataInspectorKit.Gray("unsaved") : "");
            string timedSpawns = DataInspectorKit.DescribeTimedSpawns(
                DataInspectorKit.ReadTimedSpawns(encounter.FindPropertyRelative("timedSpawns")));
            string details = "difficulty " + min.ToString("0.##") + "–" + max.ToString("0.##") + " · " +
                             (timedSpawns.Length > 0 ? "then " + timedSpawns + " · " : "") +
                             (maps == 0 ? "default board" : maps == 1 ? "1 map" : maps + " maps");

            Rect rect = GUILayoutUtility.GetRect(10f, 38f, GUILayout.ExpandWidth(true));
            DrawListRow(rect, selected, title, details, DataInspectorKit.EnemyTypeColor(type),
                enemies.Count == 0 || min > max, index);
        }

        private void DrawListRow(Rect rect, bool selected, string title, string details, Color? strip, bool hasProblem, int index)
        {
            Event current = Event.current;
            bool hovered = rect.Contains(current.mousePosition);

            if (current.type == EventType.Repaint)
            {
                if (selected)
                    EditorGUI.DrawRect(rect, new Color(SelectedColor.r, SelectedColor.g, SelectedColor.b, 0.3f));
                else if (hovered)
                    EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 0.12f));

                if (strip.HasValue)
                    EditorGUI.DrawRect(new Rect(rect.x, rect.y + 2f, 3f, rect.height - 4f), strip.Value);
            }

            float right = rect.xMax - 4f;
            if (hasProblem)
            {
                right -= 18f;
                GUI.Label(new Rect(right, rect.y + (rect.height - 16f) / 2f, 16f, 16f),
                    DataInspectorKit.Warning(new[] { "Has no enemies, or its difficulty min is above its max." }), GUIStyle.none);
            }

            if (details == null)
            {
                GUI.Label(new Rect(rect.x + 8f, rect.y, right - rect.x - 8f, rect.height), title, DataInspectorKit.RichLabel);
            }
            else
            {
                GUI.Label(new Rect(rect.x + 8f, rect.y + 2f, right - rect.x - 8f, 18f), title, DataInspectorKit.RichLabel);
                GUI.Label(new Rect(rect.x + 8f, rect.y + 19f, right - rect.x - 8f, 16f), details, DataInspectorKit.Hint);
            }

            if (current.type == EventType.MouseDown && current.button == 0 && hovered)
            {
                current.Use();
                if (NavigateTo(index))
                    RestartGUI();
            }
        }

        // The encounters the list shows, in its order: grouped by type, then by number.
        private List<int> ListedEncounters(SerializedProperty encounters)
        {
            List<int> listed = new List<int>();
            string[] terms = (_listSearch ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);

            foreach (EnemyType type in EnemyTypes)
            {
                for (int i = 0; i < encounters.arraySize; i++)
                {
                    if (EncounterTypeAt(encounters, i) != type)
                        continue;

                    SerializedProperty encounter = encounters.GetArrayElementAtIndex(i);
                    List<string> haystack = DataInspectorKit.ReadStrings(encounter.FindPropertyRelative("enemies"));
                    haystack.AddRange(DataInspectorKit.ReadStrings(encounter.FindPropertyRelative("environmentPassives")));
                    haystack.Add(encounter.FindPropertyRelative("encounterName").stringValue);
                    haystack.Add(type.ToString());
                    haystack.Add("#" + (i + 1));

                    if (terms.All(term => haystack.Any(text =>
                            !string.IsNullOrEmpty(text) && text.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)))
                    {
                        listed.Add(i);
                    }
                }
            }

            return listed;
        }

        private static EnemyType EncounterTypeAt(SerializedProperty encounters, int index)
        {
            return (EnemyType)encounters.GetArrayElementAtIndex(index).FindPropertyRelative("EncounterType").intValue;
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

        // The main area's width, minus the scrollbar and margins.
        private float ContentWidth => position.width - 28f - (_showList ? ListWidth + 1f : 0f);

        // The search applied to the enemy tiles, picked up once per layout pass so typing can't
        // change how many tiles there are between the layout pass and the events that follow it.
        private string _appliedEnemySearch = "";

        private void DrawEnemies()
        {
            if (_enemies.Count == 0)
            {
                EditorGUILayout.HelpBox("No enemies found. Add some to the enemies database first.", MessageType.Info);
                return;
            }

            DrawPalette(ContentWidth);
        }

        // Enemies grouped like the enemies database: by type, with neutrals and allies on their own.
        private void DrawPalette(float width)
        {
            Rect searchRect = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight);
            string search = _enemySearchField.OnGUI(searchRect, _enemySearch);
            if (search != _enemySearch)
            {
                _enemySearch = search;
                Repaint();
            }

            if (Event.current.type == EventType.Layout)
                _appliedEnemySearch = _enemySearch;

            List<EnemyInfo> shown = _enemies.Where(enemy => MatchesEnemySearch(enemy, _appliedEnemySearch)).ToList();
            if (shown.Count == 0)
            {
                EditorGUILayout.LabelField("No enemies match \"" + _appliedEnemySearch + "\"", DataInspectorKit.Hint);
                return;
            }

            for (int group = 0; group < PaletteGroups.Length; group++)
            {
                int groupIndex = group;
                List<EnemyInfo> inGroup = shown
                    .Where(enemy => GroupOf(enemy) == groupIndex)
                    .OrderBy(enemy => enemy.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (inGroup.Count == 0)
                    continue;

                int inEncounter = _roster.Count(name => FindEnemy(name) is EnemyInfo enemy && GroupOf(enemy) == groupIndex);
                EditorGUILayout.Space(2);
                DataInspectorKit.DrawGroupHeader(PaletteGroups[group], GroupColor(group),
                    inGroup.Count + (inEncounter > 0 ? "  ·  " + inEncounter + " in encounter" : ""));
                EditorGUILayout.Space(4);
                DrawTileGrid(inGroup.Count, EnemyTileSize, width, (rect, i) => DrawEnemyTile(rect, inGroup[i]));
            }
        }

        private static bool MatchesEnemySearch(EnemyInfo enemy, string search)
        {
            string[] terms = (search ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (terms.Length == 0)
                return true;

            List<string> haystack = new List<string>
            {
                enemy.Name,
                PaletteGroups[GroupOf(enemy)],
                enemy.Brain != null ? enemy.Brain.name : null
            };
            haystack.AddRange(enemy.Rules.Select(EnemyBrainCatalog.RuleLabel));

            return terms.All(term => haystack.Any(text =>
                !string.IsNullOrEmpty(text) && text.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        // Enemies in the encounter light up in their color with an outline and a count; the rest are
        // dimmed, so you can see what's in the encounter at a glance.
        private void DrawEnemyTile(Rect rect, EnemyInfo enemy)
        {
            Event current = Event.current;
            bool hovered = GUIUtility.hotControl == 0 && rect.Contains(current.mousePosition);

            Color color = EnemyColor(enemy);
            int inRoster = _roster.Count(name => name == enemy.Name);
            bool included = inRoster > 0;

            if (current.type == EventType.Repaint)
            {
                if (included)
                {
                    EditorGUI.DrawRect(rect, new Color(color.r, color.g, color.b, hovered ? 0.5f : 0.36f));
                    DrawOutline(rect, color, 2f);
                }
                else
                {
                    EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, hovered ? 0.2f : 0.1f));
                    EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 3f), Muted(color));
                }
            }

            Color previousColor = GUI.color;
            if (!included && !hovered)
                GUI.color = new Color(1f, 1f, 1f, 0.7f);

            Rect portrait = PortraitRect(rect);
            DrawPortrait(portrait, enemy, enemy.Name, included ? color : Muted(color));
            DrawTileCaption(rect, portrait, enemy.Name, TileDetail(enemy));
            GUI.color = previousColor;

            if (included)
                DrawBadge(new Rect(portrait.xMax - 25f, portrait.y + 3f, 22f, 16f), "×" + inRoster);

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

        private static Rect PortraitRect(Rect tile)
        {
            float size = tile.width - PortraitInset * 2f;
            return new Rect(tile.x + PortraitInset, tile.y + PortraitInset, size, size);
        }

        private void DrawTileCaption(Rect tile, Rect portrait, string title, string detail)
        {
            GUI.Label(new Rect(tile.x + 2f, portrait.yMax + 1f, tile.width - 4f, 16f), title, _tileNameStyle);
            GUI.Label(new Rect(tile.x + 2f, portrait.yMax + 16f, tile.width - 4f, 13f), detail, EditorStyles.centeredGreyMiniLabel);
        }

        private static string TileDetail(EnemyInfo enemy)
        {
            string health = enemy.MaxHealth + " HP";
            if (enemy.Neutral)
                return health + " · neutral";
            if (enemy.Ally)
                return health + " · ally";
            return enemy.Brain == null ? health + " · no brain" : health + " · move " + enemy.MoveBudget;
        }

        // A small dark tag over a portrait, for counts and spawn order.
        private void DrawBadge(Rect rect, string text)
        {
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(rect, new Color(0f, 0f, 0f, 0.65f));
            GUI.Label(rect, text, _badgeStyle);
        }

        // The character as the game draws it, else its menu icon, else its initials on its color.
        private void DrawPortrait(Rect rect, EnemyInfo enemy, string name, Color fallbackColor)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            // Rendered on first sight and kept, so a new enemy costs one render.
            Texture2D thumbnail = enemy != null ? _thumbnails?.Get(enemy.Prefab, enemy.Entry) : null;
            if (thumbnail != null)
            {
                GUI.DrawTexture(rect, thumbnail, ScaleMode.ScaleToFit);
                return;
            }

            if (enemy?.Icon != null)
            {
                DataInspectorKit.DrawSprite(rect, enemy.Icon);
                return;
            }

            EditorGUI.DrawRect(rect, fallbackColor);
            GUI.Label(rect, Initials(name), _initialsStyle);
        }

        private static int GroupOf(EnemyInfo enemy)
        {
            if (enemy.Neutral)
                return NeutralGroup;

            if (enemy.Ally)
                return AllyGroup;

            return Math.Max(0, Array.IndexOf(EnemyTypes, enemy.Type));
        }

        private static Color GroupColor(int group)
        {
            if (group == NeutralGroup)
                return DataInspectorKit.NeutralColor;

            if (group == AllyGroup)
                return DataInspectorKit.AllyColor;

            return DataInspectorKit.EnemyTypeColor(EnemyTypes[group]);
        }

        // Its type's color, gray for neutrals, green for allies, or the problem color for a name no database has.
        private static Color EnemyColor(EnemyInfo enemy)
        {
            return enemy == null ? DataInspectorKit.ProblemColor : GroupColor(GroupOf(enemy));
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

        // Selects the enemy's database with the enemy unfolded, so its live preview and fields are showing.
        private static void ShowInDatabase(EnemyInfo enemy)
        {
            if (enemy?.Database == null)
                return;

            SerializedProperty entries = new SerializedObject(enemy.Database).FindProperty("enemies");
            for (int i = 0; entries != null && i < entries.arraySize; i++)
            {
                SerializedProperty element = entries.GetArrayElementAtIndex(i);
                if (element.FindPropertyRelative("enemyName").stringValue != enemy.Name)
                    continue;

                element.isExpanded = true;
                break;
            }

            Selection.activeObject = enemy.Database;
            EditorGUIUtility.PingObject(enemy.Database);
        }

        // ---------- Roster ----------

        private string RosterHeadline()
        {
            if (_roster.Count == 0)
                return "empty";

            int health = _roster.Sum(name => FindEnemy(name)?.MaxHealth ?? 0);
            return _roster.Count + (_roster.Count == 1 ? " enemy" : " enemies") + " · " + health + " HP";
        }

        // The encounter's enemies in spawn order. Drag one to move it, right-click one for more.
        private void DrawRoster()
        {
            int controlId = GUIUtility.GetControlID(RosterDragHint, FocusType.Passive);
            _rosterRects.Clear();

            if (_roster.Count == 0)
            {
                EditorGUILayout.HelpBox("Click enemies above to add them. Order matters on boards that place enemies in order.",
                    MessageType.None);
                return;
            }

            DrawTileGrid(_roster.Count, RosterTileSize, ContentWidth, DrawRosterTile);
            HandleRosterMouse(controlId);
            if (_draggingRoster && Event.current.type == EventType.Repaint)
                DrawRosterDrag(controlId);

            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(new GUIContent(RosterStats(),
                    "Health is before map-depth scaling. Neutrals never take a turn, allies act right after the player, " +
                    "and enemies without a brain do nothing on theirs."),
                DataInspectorKit.Hint);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Clear", EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
            {
                _roster.Clear();
                MarkDirty();
                RestartGUI();
            }

            EditorGUILayout.EndHorizontal();
        }

        private string RosterStats()
        {
            List<EnemyInfo> known = _roster.Select(FindEnemy).Where(enemy => enemy != null).ToList();
            int acting = known.Count(enemy => enemy.Acts);
            int neutral = known.Count(enemy => enemy.Neutral);
            int allies = known.Count(enemy => enemy.Ally);
            int idle = known.Count(enemy => !enemy.Neutral && enemy.Brain == null);

            List<string> parts = new List<string> { "drag to reorder", acting + (acting == 1 ? " takes turns" : " take turns") };
            if (neutral > 0)
                parts.Add(neutral + " neutral");
            if (allies > 0)
                parts.Add(allies + (allies == 1 ? " ally" : " allies"));
            if (idle > 0)
                parts.Add(idle + " without a brain");
            return string.Join(" · ", parts);
        }

        private void DrawRosterTile(Rect rect, int index)
        {
            _rosterRects.Add(rect);
            string name = _roster[index];
            EnemyInfo info = FindEnemy(name);
            Color color = EnemyColor(info);
            Event current = Event.current;
            bool hovered = GUIUtility.hotControl == 0 && rect.Contains(current.mousePosition);

            if (current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(rect, new Color(0f, 0f, 0f, hovered ? 0.18f : 0.1f));
                EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 3f), color);
            }

            // The tile being dragged stays put, faded, until it's dropped somewhere else.
            Color previousColor = GUI.color;
            if (_draggingRoster && index == _pressedRoster)
                GUI.color = new Color(1f, 1f, 1f, 0.3f);

            Rect portrait = PortraitRect(rect);
            DrawPortrait(portrait, info, name, color);
            DrawTileCaption(rect, portrait, info != null ? name : name + " (missing)",
                info != null ? TileDetail(info) : "not in the database");
            GUI.color = previousColor;

            DrawBadge(new Rect(portrait.x + 3f, portrait.y + 3f, 20f, 16f), (index + 1).ToString());
            if (GUI.Button(new Rect(portrait.xMax - 19f, portrait.y + 3f, 16f, 16f),
                    new GUIContent("×", "Remove from the encounter"), _tileButtonStyle))
            {
                _roster.RemoveAt(index);
                MarkDirty();
                RestartGUI();
            }
        }

        private void HandleRosterMouse(int controlId)
        {
            Event current = Event.current;
            switch (current.GetTypeForControl(controlId))
            {
                case EventType.MouseDown:
                {
                    int index = RosterIndexAt(current.mousePosition);
                    if (index < 0)
                        return;

                    if (current.button == 1)
                    {
                        ShowRosterMenu(index);
                        current.Use();
                        return;
                    }

                    if (current.button != 0)
                        return;

                    _pressedRoster = index;
                    _pressPosition = current.mousePosition;
                    _draggingRoster = false;
                    GUIUtility.hotControl = controlId;
                    current.Use();
                    return;
                }

                case EventType.MouseDrag:
                {
                    if (GUIUtility.hotControl != controlId)
                        return;

                    if (!_draggingRoster && (current.mousePosition - _pressPosition).sqrMagnitude > 16f)
                        _draggingRoster = true;

                    current.Use();
                    Repaint();
                    return;
                }

                case EventType.MouseUp:
                {
                    if (GUIUtility.hotControl != controlId)
                        return;

                    int from = _pressedRoster;
                    bool dragged = _draggingRoster;
                    EndRosterDrag();
                    current.Use();
                    if (from < 0 || from >= _roster.Count)
                        return;

                    if (!dragged)
                        return;

                    int insert = RosterDropIndex(current.mousePosition, out _);
                    int to = insert > from ? insert - 1 : insert;
                    if (insert >= 0 && to != from)
                        MoveRosterEntry(from, to);
                    return;
                }

                case EventType.KeyDown:
                {
                    if (GUIUtility.hotControl != controlId || current.keyCode != KeyCode.Escape)
                        return;

                    EndRosterDrag();
                    current.Use();
                    Repaint();
                    return;
                }
            }
        }

        private void EndRosterDrag()
        {
            GUIUtility.hotControl = 0;
            _pressedRoster = -1;
            _draggingRoster = false;
        }

        // A line where the dragged tile would land, and the tile itself under the mouse.
        private void DrawRosterDrag(int controlId)
        {
            Vector2 mouse = Event.current.mousePosition;
            if (RosterDropIndex(mouse, out Rect marker) >= 0)
                EditorGUI.DrawRect(marker, SelectedColor);

            if (_pressedRoster >= 0 && _pressedRoster < _roster.Count)
            {
                string name = _roster[_pressedRoster];
                EnemyInfo info = FindEnemy(name);
                Color previousColor = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.85f);
                DrawPortrait(new Rect(mouse.x - 28f, mouse.y - 28f, 56f, 56f), info, name, EnemyColor(info));
                GUI.color = previousColor;
            }

            EditorGUIUtility.AddCursorRect(new Rect(mouse.x - 2000f, mouse.y - 2000f, 4000f, 4000f), MouseCursor.MoveArrow, controlId);
        }

        private int RosterIndexAt(Vector2 mouse)
        {
            for (int i = 0; i < _rosterRects.Count; i++)
            {
                if (_rosterRects[i].Contains(mouse))
                    return i;
            }

            return -1;
        }

        // Where a dragged tile would land: before the nearest tile if the mouse is on its left half,
        // after it if on its right half. marker is the line to draw there.
        private int RosterDropIndex(Vector2 mouse, out Rect marker)
        {
            marker = default;
            int nearest = -1;
            float best = float.MaxValue;
            for (int i = 0; i < _rosterRects.Count; i++)
            {
                Rect rect = _rosterRects[i];
                float dx = Mathf.Max(rect.xMin - mouse.x, 0f, mouse.x - rect.xMax);
                float dy = Mathf.Max(rect.yMin - mouse.y, 0f, mouse.y - rect.yMax);
                // Rows count for more than columns, so dropping in a row's gap stays in that row.
                float distance = dx * dx + dy * dy * 4f;
                if (distance < best)
                {
                    best = distance;
                    nearest = i;
                }
            }

            if (nearest < 0)
                return -1;

            Rect target = _rosterRects[nearest];
            bool after = mouse.x >= target.center.x;
            float x = after ? target.xMax + TileSpacing / 2f : target.xMin - TileSpacing / 2f;
            marker = new Rect(x - 1.5f, target.y, 3f, target.height);
            return after ? nearest + 1 : nearest;
        }

        private void ShowRosterMenu(int index)
        {
            string name = _roster[index];
            EnemyInfo info = FindEnemy(name);
            int last = _roster.Count - 1;
            GenericMenu menu = new GenericMenu();

            // The menu runs after this GUI pass, so check the encounter hasn't changed under it.
            void AddItem(string label, bool enabled, Action change)
            {
                if (!enabled)
                {
                    menu.AddDisabledItem(new GUIContent(label));
                    return;
                }

                menu.AddItem(new GUIContent(label), false, () =>
                {
                    if (index >= _roster.Count || _roster[index] != name)
                        return;

                    change();
                    MarkDirty();
                    Repaint();
                });
            }

            AddItem("Add another " + name, true, () => _roster.Insert(index + 1, name));
            AddItem("Remove", true, () => _roster.RemoveAt(index));
            menu.AddSeparator("");
            AddItem("Move to front", index > 0, () =>
            {
                _roster.RemoveAt(index);
                _roster.Insert(0, name);
            });
            AddItem("Move to back", index < last, () =>
            {
                _roster.RemoveAt(index);
                _roster.Add(name);
            });

            if (info != null)
            {
                menu.AddSeparator("");
                menu.AddItem(new GUIContent("Inspect " + name), false, () => ShowInDatabase(info));
                if (info.Brain != null)
                    menu.AddItem(new GUIContent("Edit brain (" + info.Brain.name + ")"), false, () => EnemyBrainGraphWindow.OpenBrain(info.Brain));
            }

            menu.ShowAsContext();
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

        // ---------- Timed spawns ----------

        // One row per spawn: [enemy] × [count] after [turns] turns, and a button to remove it.
        private void DrawTimedSpawns()
        {
            string[] names = _enemies.Select(enemy => enemy.Name).ToArray();
            int remove = -1;

            EditorGUI.BeginChangeCheck();
            for (int i = 0; i < _timedSpawns.Count; i++)
            {
                TimedSpawn spawn = _timedSpawns[i];
                EditorGUILayout.BeginHorizontal();

                // A name the enemies database doesn't have stays as it is, marked, until another one is picked.
                int selected = Array.IndexOf(names, spawn.enemy);
                bool unknown = selected < 0;
                string[] options = unknown
                    ? names.Prepend(spawn.IsSet ? spawn.enemy + " (not found)" : "(choose an enemy)").ToArray()
                    : names;
                if (unknown)
                    selected = 0;

                int picked = EditorGUILayout.Popup(selected, options);
                if (picked != selected)
                    spawn.enemy = names[unknown ? picked - 1 : picked];

                GUILayout.Label("×", GUILayout.Width(12f));
                spawn.count = Mathf.Max(1, EditorGUILayout.IntField(spawn.count, GUILayout.Width(36f)));
                GUILayout.Label("after", GUILayout.Width(32f));
                spawn.afterTurns = Mathf.Max(1, EditorGUILayout.IntField(spawn.afterTurns, GUILayout.Width(36f)));
                GUILayout.Label(spawn.afterTurns == 1 ? "turn" : "turns", GUILayout.Width(36f));

                if (GUILayout.Button(DataInspectorKit.Icon("Toolbar Minus", "−", "Remove this timed spawn"),
                        EditorStyles.miniButton, GUILayout.Width(24f)))
                {
                    remove = i;
                }

                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            bool add = GUILayout.Button(new GUIContent("Add timed spawn",
                    "Bring in more enemies partway through the fight."), EditorStyles.miniButton, GUILayout.Width(120f));
            EditorGUILayout.EndHorizontal();

            if (EditorGUI.EndChangeCheck())
                _dirty = true;

            if (remove < 0 && !add)
                return;

            if (remove >= 0)
                _timedSpawns.RemoveAt(remove);
            if (add)
                _timedSpawns.Add(NewTimedSpawn());

            _dirty = true;
            // The rows below were laid out for the old list.
            RestartGUI();
        }

        // Arrives a few turns after the last one, as the next wave.
        private TimedSpawn NewTimedSpawn()
        {
            TimedSpawn last = _timedSpawns.LastOrDefault();
            string enemy = last?.enemy ?? _roster.FirstOrDefault() ?? _enemies.FirstOrDefault()?.Name;
            return new TimedSpawn { enemy = enemy, count = 1, afterTurns = (last?.AfterTurns ?? 0) + 3 };
        }

        // ---------- Settings ----------

        private void DrawSettings()
        {
            EditorGUI.BeginChangeCheck();

            _name = EditorGUILayout.TextField(new GUIContent("Name", "What this encounter is called, like \"Sniper Nest\"."),
                _name ?? "");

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

            _startingCombat = EditorGUILayout.Toggle(new GUIContent("Starting Combat",
                "Only starting combats show up on the run's first fight, and later fights leave them out."), _startingCombat);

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

            DrawTileGrid(_allMaps.Count, BoardTileSize, ContentWidth, (rect, i) => DrawBoardTile(rect, _allMaps[i]));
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
                return "enemies start " + BoardMapEditor.EnemyDistanceText(data) + " away";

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
                EnemyInfo info = enemy != null ? FindEnemy(enemy) : null;

                Handles.color = info != null ? EnemyColor(info) : OpenSpawnColor;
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
            string timedSpawns = DataInspectorKit.DescribeTimedSpawns(_timedSpawns);
            string heading = string.IsNullOrWhiteSpace(_name)
                ? "<b>" + _type + "</b>"
                : "<b>" + _name.Trim() + "</b>  " + _type;
            GUILayout.Label(heading + "  " + summary + "  " +
                            DataInspectorKit.Gray("difficulty " + _difficultyMin.ToString("0.##") + "–" +
                                                  _difficultyMax.ToString("0.##") +
                                                  (timedSpawns.Length > 0 ? " · then " + timedSpawns : "")),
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

            List<string> missing = _roster.Where(name => FindEnemy(name) == null).Distinct().ToList();
            if (missing.Count > 0)
                checks.Add(("Not in the enemies database: " + string.Join(", ", missing) + ".", MessageType.Warning));

            if (_timedSpawns.Any(spawn => !spawn.IsSet))
                checks.Add(("A timed spawn has no enemy, so it does nothing.", MessageType.Warning));

            List<string> missingTimed = _timedSpawns
                .Where(spawn => spawn.IsSet && FindEnemy(spawn.enemy) == null)
                .Select(spawn => spawn.enemy)
                .Distinct()
                .ToList();
            if (missingTimed.Count > 0)
                checks.Add(("Timed spawns not in the enemies database: " + string.Join(", ", missingTimed) + ".",
                    MessageType.Warning));

            if (_roster.Count > 0 && missing.Count == 0 && !_roster.Any(name => FindEnemy(name).Acts))
                checks.Add(("Nothing here takes a turn: neutrals never do, and enemies without a brain do nothing on theirs.",
                    MessageType.Warning));

            if (_roster.Count > 0 && missing.Count == 0 && !_roster.Any(name => FindEnemy(name).IsFoe))
                checks.Add(("There are no enemies here, only neutrals or allies, so the fight is won as soon as it starts.",
                    MessageType.Warning));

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
            encounter.FindPropertyRelative("encounterName").stringValue = _name.Trim();
            encounter.FindPropertyRelative("startingCombat").boolValue = _startingCombat;
            encounter.FindPropertyRelative("EncounterType").intValue = (int)_type;
            encounter.FindPropertyRelative("DifficultyMin").floatValue = _difficultyMin;
            encounter.FindPropertyRelative("DifficultyMax").floatValue = _difficultyMax;
            WriteStrings(encounter.FindPropertyRelative("enemies"), _roster);
            DataInspectorKit.WriteTimedSpawns(encounter.FindPropertyRelative("timedSpawns"), _timedSpawns);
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

            // "Save as new" from an existing encounter moves you to the copy, so Back returns to the original.
            if (wasNew && _editingIndex != NewEncounter)
            {
                Remember(_back, _editingIndex);
                _forward.Clear();
            }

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

        // Lays out count tiles of a fixed size, wrapping to fit width. Layout needs the column count
        // before it hands out rects, so the caller works out the width from the window's.
        private static void DrawTileGrid(int count, Vector2 tileSize, float width, Action<Rect, int> drawTile)
        {
            int columns = Mathf.Max(1, Mathf.FloorToInt((width + TileSpacing) / (tileSize.x + TileSpacing)));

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
            if (_stylesBuilt)
                return;

            _stylesBuilt = true;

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
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(0, 0, 0, 0),
                normal = { textColor = Color.white }
            };
            _tileButtonStyle = new GUIStyle(EditorStyles.miniButton)
            {
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(0, 0, 0, 1),
                margin = new RectOffset(0, 0, 0, 0),
                fixedHeight = 0f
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
