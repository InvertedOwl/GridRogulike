using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Entities.Enemies;
using ScriptableObjects;
using Spine.Unity;
using UnityEditor;
using UnityEngine;

namespace GridRoguelike.EditorTools
{
    // Enemies grouped by type, with neutrals and allies on their own, each row showing the character itself.
    // Unfolding one shows a live preview of the enemy exactly as the game builds it from the base prefab,
    // with its health bar, status icons and intent bubble, each of which can be dragged up or down by its
    // line, above every field that makes the enemy. Renaming an enemy also renames it in every encounter, since encounters refer to
    // enemies by name.
    [CustomEditor(typeof(EnemiesData))]
    public class EnemiesDataEditor : Editor
    {
        private static readonly EnemyType[] EnemyTypes = (EnemyType[])Enum.GetValues(typeof(EnemyType));
        private static readonly string[] GroupNames = EnemyTypes.Select(type => type.ToString()).Append("Neutral").Append("Ally").ToArray();
        private static readonly int NeutralGroup = EnemyTypes.Length;
        private static readonly int AllyGroup = EnemyTypes.Length + 1;
        private static readonly Color EmptyThumbnailColor = new Color(0f, 0f, 0f, 0.2f);

        private const float RowHeight = 40f;
        private const float ThumbnailSize = 36f;
        private const int ThumbnailPixels = 72;
        private const float PreviewHeight = 230f;
        private const string AnimatePref = "GridRoguelike.EnemiesDataEditor.Animate";
        private const string GuidesPref = "GridRoguelike.EnemiesDataEditor.Guides";

        // Below this much room the fields stay in one column.
        private const float TwoColumnMinWidth = 700f;
        private const float ColumnGap = 16f;
        // Labels in a column take this share of it, but never less than the minimum, so long labels still fit.
        private const float ColumnLabelFraction = 0.4f;
        private const float MinColumnLabelWidth = 130f;

        private DataListView _view;
        private List<SerializedObject> _encounterDatabases = new List<SerializedObject>();
        private readonly Dictionary<string, int> _encountersUsing = new Dictionary<string, int>();
        private Dictionary<string, int> _nameCounts = new Dictionary<string, int>();

        // One live preview per unfolded enemy, keyed by its property path; dropped once it's folded.
        private readonly Dictionary<string, EnemyPreview> _livePreviews = new Dictionary<string, EnemyPreview>();
        private readonly HashSet<string> _livePreviewsDrawn = new HashSet<string>();
        private bool _drewLivePreview;
        private bool _animate;
        private bool _showGuides;

        // Row pictures are rendered once per character and kept until the inspector closes.
        private EnemyThumbnails _thumbnails;

        private EnemyRig BasePrefab => serializedObject.FindProperty("baseEnemyPrefab").objectReferenceValue as EnemyRig;

        private void OnEnable()
        {
            _animate = EditorPrefs.GetBool(AnimatePref, true);
            _showGuides = EditorPrefs.GetBool(GuidesPref, true);
            _thumbnails = new EnemyThumbnails(ThumbnailPixels);

            _encounterDatabases = AssetDatabase.FindAssets("t:" + nameof(EncounterDatabase))
                .Select(guid => AssetDatabase.LoadAssetAtPath<EncounterDatabase>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(database => database != null)
                .Select(database => new SerializedObject(database))
                .ToList();

            _view = new DataListView(serializedObject, "enemies")
            {
                ItemName = "enemy",
                ItemNamePlural = "enemies",
                RowHeight = RowHeight,
                GroupNames = GroupNames,
                GetGroup = GroupOf,
                GetGroupColor = GroupColor,
                GetStripColor = element => GroupColor(GroupOf(element)),
                GetSortKey = element => DataInspectorKit.ReadString(element, "enemyName"),
                GetSearchText = element => new[]
                {
                    DataInspectorKit.ReadString(element, "enemyName"),
                    GroupNames[GroupOf(element)],
                    element.FindPropertyRelative("brain").objectReferenceValue?.name,
                    element.FindPropertyRelative("skeleton").objectReferenceValue?.name
                },
                DrawRow = DrawSummary,
                DrawBody = DrawBody,
                GetProblems = GetProblems,
                ResetNewItem = element => element.boxedValue = new EnemiesData.EnemyEntry(),
                DropHint = "Drop Spine skeletons or sprites here to add enemies",
                AcceptsDrop = dropped => dropped is SkeletonDataAsset || dropped is Sprite || dropped is Texture2D,
                OnDrop = AddDropped
            };
        }

        private void OnDisable()
        {
            foreach (EnemyPreview preview in _livePreviews.Values)
                preview.Dispose();
            _livePreviews.Clear();

            _thumbnails?.Dispose();
            _thumbnails = null;
        }

        public override bool RequiresConstantRepaint()
        {
            return _animate && _drewLivePreview && !EditorApplication.isPlayingOrWillChangePlaymode;
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            _nameCounts = DataInspectorKit.CountValues(serializedObject.FindProperty("enemies"), "enemyName");
            CountEncounterUsage();
            _drewLivePreview = false;

            SerializedProperty basePrefab = serializedObject.FindProperty("baseEnemyPrefab");
            EditorGUILayout.PropertyField(basePrefab, new GUIContent("Base enemy prefab", basePrefab.tooltip));
            if (basePrefab.objectReferenceValue == null)
            {
                EditorGUILayout.HelpBox("No base enemy prefab, so no enemy can spawn. Use Assets/Prefabs/Entities/Enemy.prefab.",
                    MessageType.Error);
            }

            if (GUILayout.Button(new GUIContent("Build an encounter with these enemies",
                    "Opens the Encounter Builder: click enemies to make an encounter, pick boards, and save it."),
                    GUILayout.Height(24f)))
            {
                EncounterBuilderWindow.Open(null, -1);
                GUIUtility.ExitGUI();
            }

            EditorGUILayout.Space(4);
            _view.OnGUI();
            serializedObject.ApplyModifiedProperties();

            if (Event.current.type == EventType.Repaint)
                DropFoldedPreviews();
        }

        // ---------- Rows ----------

        private void DrawSummary(Rect rect, SerializedProperty element)
        {
            Rect pictureRect = new Rect(rect.x, rect.y + (rect.height - ThumbnailSize) / 2f, ThumbnailSize, ThumbnailSize);
            DrawPicture(pictureRect, element);

            float x = pictureRect.xMax + 8f;
            Rect textRect = new Rect(x, rect.y + 3f, rect.xMax - x, rect.height - 6f);

            string name = DataInspectorKit.ReadString(element, "enemyName");
            string title = string.IsNullOrEmpty(name) ? "<i>Unnamed</i>" : name;
            GUI.Label(new Rect(textRect.x, textRect.y, textRect.width, textRect.height / 2f),
                "<b>" + title + "</b>", DataInspectorKit.RichLabel);
            GUI.Label(new Rect(textRect.x, textRect.y + textRect.height / 2f, textRect.width, textRect.height / 2f),
                DataInspectorKit.Gray(Details(element, name)), DataInspectorKit.RichLabel);
        }

        private string Details(SerializedProperty element, string name)
        {
            List<string> parts = new List<string>
            {
                element.FindPropertyRelative("maxHealth").intValue + " HP"
            };

            if (IsNeutral(element))
            {
                parts.Insert(0, "Neutral");
            }
            else
            {
                if (IsAlly(element))
                    parts.Insert(0, "Ally");

                UnityEngine.Object brain = element.FindPropertyRelative("brain").objectReferenceValue;
                parts.Add(brain != null ? brain.name : "no brain");
            }

            int used = !string.IsNullOrEmpty(name) && _encountersUsing.TryGetValue(name, out int count) ? count : 0;
            parts.Add(used == 0 ? "not in any encounter" : used == 1 ? "in 1 encounter" : "in " + used + " encounters");
            return string.Join("  ·  ", parts);
        }

        // The rendered character if it has one, else its menu icon, else an empty slot.
        private void DrawPicture(Rect rect, SerializedProperty element)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            Texture2D thumbnail = _thumbnails?.Get(BasePrefab, element);
            if (thumbnail != null)
            {
                GUI.DrawTexture(rect, thumbnail, ScaleMode.ScaleToFit);
                return;
            }

            if (element.FindPropertyRelative("enemyIconPrefab").objectReferenceValue is Sprite icon)
                DataInspectorKit.DrawSprite(rect, icon);
            else
                EditorGUI.DrawRect(rect, EmptyThumbnailColor);
        }

        // ---------- Unfolded enemy ----------

        private void DrawBody(SerializedProperty element)
        {
            DrawPreview(element);
            EditorGUILayout.Space(4);

            // Layout needs the widths before it hands out rects, so work them out from the inspector's width minus
            // its margins, the box padding and the scrollbar, the same way DataListView's grid does.
            float available = EditorGUIUtility.currentViewWidth - 56f;
            if (available < TwoColumnMinWidth)
            {
                DrawIdentityAndStats(element);
                DrawLookAndUi(element);
                return;
            }

            // A wide inspector shows who the enemy is and its stats on the left, and its look and UI on the right.
            float columnWidth = (available - ColumnGap) / 2f;
            float inspectorLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = Mathf.Max(MinColumnLabelWidth, columnWidth * ColumnLabelFraction);
            try
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUILayout.VerticalScope(GUILayout.Width(columnWidth)))
                        DrawIdentityAndStats(element);

                    GUILayout.Space(ColumnGap);

                    using (new EditorGUILayout.VerticalScope(GUILayout.Width(columnWidth)))
                        DrawLookAndUi(element);
                }
            }
            finally
            {
                EditorGUIUtility.labelWidth = inspectorLabelWidth;
            }
        }

        private void DrawIdentityAndStats(SerializedProperty element)
        {
            DrawSection("Who it is");
            DrawNameField(element);
            Field(element, "enemyType", "Type");
            Field(element, "side", "Side");
            if (IsNeutral(element))
                Field(element, "immuneToEnemies", "Enemies can't hit it");
            Field(element, "enemyIconPrefab", "Menu icon");

            DrawSection("Stats");
            Field(element, "maxHealth", "Max health");
            bool neutral = IsNeutral(element);
            using (new EditorGUI.DisabledScope(neutral))
            {
                DrawBrainField(element);
                using (new EditorGUI.DisabledScope(element.FindPropertyRelative("brain").objectReferenceValue == null))
                    Field(element, "moveBudget", "Move budget");
            }

            Field(element, "startingStatuses", "Starting statuses");

            if (neutral)
                DrawHint("Neutrals never take a turn, so they don't use a brain.");
            else if (IsAlly(element))
                DrawHint("Allies act right after the player. Aim their brain at Closest Opponent, not Player.");
        }

        private static void DrawLookAndUi(SerializedProperty element)
        {
            DrawSection("Look");
            Field(element, "skeleton", "Spine character");
            bool animated = element.FindPropertyRelative("skeleton").objectReferenceValue != null;
            using (new EditorGUI.DisabledScope(animated))
                Field(element, "sprite", "Sprite");
            if (animated)
                DrawHint("The sprite is only used when there's no Spine character.");
            Field(element, "characterOffset", "Offset");
            Field(element, "characterScale", "Scale");
            Field(element, "turnOrderIcon", "Turn order face");

            DrawSection("Where its UI sits");
            Field(element, "healthBarHeight", "Health bar height");
            Field(element, "statusIconsHeight", "Status icons height");
            Field(element, "intentHeight", "Intent bubble height");
        }

        // A small note under a field, lined up with the field values and wrapping to fit a column.
        private static void DrawHint(string text)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(EditorGUIUtility.labelWidth + 2f);
                GUILayout.Label(text, EditorStyles.wordWrappedMiniLabel);
            }
        }

        private void DrawPreview(SerializedProperty element)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                EditorGUI.BeginChangeCheck();
                _animate = GUILayout.Toggle(_animate, new GUIContent("Animate", "Play the character's idle animation."),
                    EditorStyles.miniButtonLeft, GUILayout.Width(64f));
                _showGuides = GUILayout.Toggle(_showGuides,
                    new GUIContent("Guides", "Show lines through the health bar, status icons and intent bubble. Drag a line to move that part."),
                    EditorStyles.miniButtonRight, GUILayout.Width(64f));
                if (EditorGUI.EndChangeCheck())
                {
                    EditorPrefs.SetBool(AnimatePref, _animate);
                    EditorPrefs.SetBool(GuidesPref, _showGuides);
                }
            }

            Rect rect = GUILayoutUtility.GetRect(10f, PreviewHeight, GUILayout.ExpandWidth(true));
            EnemyRig prefab = BasePrefab;
            if (prefab == null)
            {
                EditorGUI.HelpBox(rect, "Set the base enemy prefab to see this enemy.", MessageType.Info);
                return;
            }

            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorGUI.HelpBox(rect, "The preview is paused while the game is running.", MessageType.Info);
                return;
            }

            string key = element.propertyPath;
            if (!_livePreviews.TryGetValue(key, out EnemyPreview preview))
                _livePreviews[key] = preview = new EnemyPreview(withUi: true);
            _livePreviewsDrawn.Add(key);
            _drewLivePreview = true;

            // Dragging a line in the preview writes the new height straight into the entry.
            if (preview.DrawLive(rect, prefab, element, _animate, _showGuides))
                Repaint();
        }

        private void DropFoldedPreviews()
        {
            foreach (string key in _livePreviews.Keys.Where(key => !_livePreviewsDrawn.Contains(key)).ToList())
            {
                _livePreviews[key].Dispose();
                _livePreviews.Remove(key);
            }

            _livePreviewsDrawn.Clear();
        }

        private static void DrawSection(string title)
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        }

        private static void Field(SerializedProperty element, string field, string label)
        {
            SerializedProperty property = element.FindPropertyRelative(field);
            EditorGUILayout.PropertyField(property, new GUIContent(label, property.tooltip));
        }

        private void DrawNameField(SerializedProperty element)
        {
            SerializedProperty nameProperty = element.FindPropertyRelative("enemyName");
            string oldName = nameProperty.stringValue;

            // Delayed so a rename lands once, when you press Enter or click away, not per keystroke.
            EditorGUI.BeginChangeCheck();
            string newName = EditorGUILayout.DelayedTextField(
                new GUIContent("Name", "Encounters refer to enemies by this name. Renaming updates them too."),
                oldName);
            if (EditorGUI.EndChangeCheck() && newName != oldName)
            {
                nameProperty.stringValue = newName;
                RenameInEncounters(oldName, newName);
            }
        }

        private static void DrawBrainField(SerializedProperty element)
        {
            SerializedProperty brainProperty = element.FindPropertyRelative("brain");
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(brainProperty, new GUIContent("Brain", brainProperty.tooltip));
                if (brainProperty.objectReferenceValue is EnemyBrainData brain &&
                    GUILayout.Button(new GUIContent("Edit", "Open this brain in the Enemy Brain Graph."),
                        EditorStyles.miniButton, GUILayout.Width(40f)))
                {
                    EnemyBrainGraphWindow.OpenBrain(brain);
                    GUIUtility.ExitGUI();
                }
            }
        }

        // ---------- Problems and drops ----------

        private List<string> GetProblems(SerializedProperty element)
        {
            List<string> problems = new List<string>();
            string name = DataInspectorKit.ReadString(element, "enemyName");

            if (string.IsNullOrEmpty(name))
                problems.Add("Has no name, so encounters can't use it.");
            else if (_nameCounts.TryGetValue(name, out int count) && count > 1)
                problems.Add("Another enemy is also called \"" + name + "\". The game uses the last one.");

            if (element.FindPropertyRelative("skeleton").objectReferenceValue == null &&
                element.FindPropertyRelative("sprite").objectReferenceValue == null)
                problems.Add("Has no Spine character or sprite, so it's invisible.");

            if (element.FindPropertyRelative("maxHealth").intValue <= 0)
                problems.Add("Has no health, so it dies as soon as it spawns.");

            return problems;
        }

        // A dropped Spine skeleton or sprite becomes a new enemy named after it.
        private static void AddDropped(SerializedProperty array, List<UnityEngine.Object> dropped)
        {
            foreach (UnityEngine.Object item in dropped)
            {
                SkeletonDataAsset skeleton = item as SkeletonDataAsset;
                Sprite sprite = item as Sprite;
                if (item is Texture2D texture)
                    sprite = AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GetAssetPath(texture));
                if (skeleton == null && sprite == null)
                    continue;

                array.InsertArrayElementAtIndex(array.arraySize);
                SerializedProperty element = array.GetArrayElementAtIndex(array.arraySize - 1);
                element.boxedValue = new EnemiesData.EnemyEntry
                {
                    enemyName = NameFor(item),
                    skeleton = skeleton,
                    sprite = skeleton == null ? sprite : null
                };
                element.isExpanded = true;
            }
        }

        // Spine exports are all called skeleton_SkeletonData, so name those after their folder.
        private static string NameFor(UnityEngine.Object item)
        {
            if (item is not SkeletonDataAsset)
                return item.name;

            string folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(item));
            return string.IsNullOrEmpty(folder) ? item.name : Path.GetFileName(folder);
        }

        // ---------- Grouping ----------

        private static bool IsNeutral(SerializedProperty element)
        {
            return element.FindPropertyRelative("side").intValue == (int)EnemiesData.Side.Neutral;
        }

        private static bool IsAlly(SerializedProperty element)
        {
            return element.FindPropertyRelative("side").intValue == (int)EnemiesData.Side.Ally;
        }

        private static int GroupOf(SerializedProperty element)
        {
            if (IsNeutral(element))
                return NeutralGroup;

            if (IsAlly(element))
                return AllyGroup;

            return Math.Max(0, Array.IndexOf(EnemyTypes, (EnemyType)element.FindPropertyRelative("enemyType").intValue));
        }

        private static Color GroupColor(int group)
        {
            if (group == NeutralGroup)
                return DataInspectorKit.NeutralColor;

            if (group == AllyGroup)
                return DataInspectorKit.AllyColor;

            return DataInspectorKit.EnemyTypeColor(EnemyTypes[group]);
        }

        // ---------- Encounters ----------

        // Counts each encounter once per enemy it contains, however many copies of that enemy it has.
        private void CountEncounterUsage()
        {
            _encountersUsing.Clear();
            foreach (SerializedObject database in _encounterDatabases)
            {
                if (database.targetObject == null)
                    continue;

                database.Update();
                SerializedProperty encounters = database.FindProperty("encounters");
                if (encounters == null)
                    continue;

                for (int i = 0; i < encounters.arraySize; i++)
                {
                    SerializedProperty encounter = encounters.GetArrayElementAtIndex(i);
                    SerializedProperty enemies = encounter.FindPropertyRelative("enemies");
                    HashSet<string> names = new HashSet<string>();
                    for (int j = 0; j < enemies.arraySize; j++)
                        names.Add(enemies.GetArrayElementAtIndex(j).stringValue);
                    foreach (TimedSpawn spawn in DataInspectorKit.ReadTimedSpawns(encounter.FindPropertyRelative("timedSpawns")))
                        names.Add(spawn.enemy);

                    foreach (string name in names)
                        _encountersUsing[name] = _encountersUsing.TryGetValue(name, out int count) ? count + 1 : 1;
                }
            }
        }

        private void RenameInEncounters(string oldName, string newName)
        {
            // Leave encounters alone if the old name is blank or another enemy still has it.
            if (string.IsNullOrEmpty(oldName) || (_nameCounts.TryGetValue(oldName, out int count) && count > 1))
                return;

            int renamed = 0;
            foreach (SerializedObject database in _encounterDatabases)
            {
                if (database.targetObject == null)
                    continue;

                database.Update();
                SerializedProperty encounters = database.FindProperty("encounters");
                if (encounters == null)
                    continue;

                int renamedHere = 0;
                for (int i = 0; i < encounters.arraySize; i++)
                {
                    SerializedProperty encounter = encounters.GetArrayElementAtIndex(i);
                    SerializedProperty enemies = encounter.FindPropertyRelative("enemies");
                    for (int j = 0; j < enemies.arraySize; j++)
                    {
                        SerializedProperty slot = enemies.GetArrayElementAtIndex(j);
                        if (slot.stringValue != oldName)
                            continue;

                        slot.stringValue = newName;
                        renamedHere++;
                    }

                    SerializedProperty timedSpawns = encounter.FindPropertyRelative("timedSpawns");
                    for (int j = 0; timedSpawns != null && j < timedSpawns.arraySize; j++)
                    {
                        SerializedProperty slot = timedSpawns.GetArrayElementAtIndex(j).FindPropertyRelative("enemy");
                        if (slot.stringValue != oldName)
                            continue;

                        slot.stringValue = newName;
                        renamedHere++;
                    }
                }

                if (renamedHere > 0)
                    database.ApplyModifiedProperties();
                renamed += renamedHere;
            }

            if (renamed > 0)
                Debug.Log("Renamed enemy \"" + oldName + "\" to \"" + newName + "\" in " + renamed +
                          " encounter slot" + (renamed == 1 ? "" : "s") + ".");
        }
    }
}
