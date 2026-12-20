using System;
using System.Collections.Generic;
using System.Linq;
using Cards.CardList;
using Entities.Enemies;
using Grid;
using ScriptableObjects;
using StateManager;
using Types.Passives;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEditorInternal;
using UnityEngine;

namespace GridRoguelike.EditorTools
{
    // An encounter list that's quick to get around: each encounter folds down to a one-line summary,
    // encounters are grouped by type and can be searched, and enemies, passives and card rewards are
    // picked from what exists instead of typed by hand, with a warning on anything that doesn't match.
    [CustomEditor(typeof(EncounterDatabase))]
    public class EncounterDatabaseEditor : Editor
    {
        private readonly struct PickerOption
        {
            public readonly string Value;
            public readonly string Label;

            public PickerOption(string value, string label)
            {
                Value = value;
                Label = label;
            }
        }

        private static readonly EnemyType[] EnemyTypes = (EnemyType[])Enum.GetValues(typeof(EnemyType));
        private static readonly string[] TypeFilterLabels =
            new[] { "All" }.Concat(EnemyTypes.Select(type => type.ToString())).ToArray();

        private static readonly Color ProblemTint = new Color(1f, 0.72f, 0.45f);
        private const string DetailColor = "#8C8C8C";

        // Static so the search and filter stay put when you select something else and come back.
        private static string _search = "";
        private static int _typeFilter;

        private SerializedProperty _encounters;
        private SearchField _searchField;
        private readonly Dictionary<string, ReorderableList> _lists = new Dictionary<string, ReorderableList>();
        private int _lastEncounterCount = -1;

        private List<PickerOption> _enemyOptions = new List<PickerOption>();
        private HashSet<string> _enemyNames = new HashSet<string>();
        private List<PickerOption> _passiveOptions = new List<PickerOption>();
        private HashSet<string> _passiveNames = new HashSet<string>();
        private List<PickerOption> _cardOptions = new List<PickerOption>();
        private HashSet<string> _cardIds = new HashSet<string>();

        private GUIStyle _summaryStyle;
        private GUIStyle _groupStyle;
        private GUIStyle _listHeaderStyle;
        private GUIStyle _hintStyle;
        private GUIContent _addContent;
        private GUIContent _removeContent;
        private GUIContent _editContent;
        private GUIContent _duplicateContent;
        private GUIContent _deleteContent;
        private GUIContent _warningContent;

        private void OnEnable()
        {
            _encounters = serializedObject.FindProperty("encounters");
            _searchField = new SearchField();
            LoadPickerOptions();
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
        }

        private void OnUndoRedo()
        {
            _lists.Clear();
            Repaint();
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EnsureStyles();

            if (_encounters == null)
            {
                EditorGUILayout.HelpBox("Couldn't find the encounters list.", MessageType.Error);
                return;
            }

            if (_encounters.arraySize != _lastEncounterCount)
            {
                _lists.Clear();
                _lastEncounterCount = _encounters.arraySize;
            }

            DrawToolbar();
            EditorGUILayout.Space(4);

            if (_encounters.arraySize == 0)
                EditorGUILayout.HelpBox("No encounters yet. Press \"+ Add encounter\" to make one.", MessageType.Info);
            else
                DrawGroups();

            serializedObject.ApplyModifiedProperties();
        }

        // ---------- Toolbar ----------

        private void DrawToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            _search = _searchField.OnToolbarGUI(_search, GUILayout.MinWidth(80f));
            GUILayout.Space(6f);
            _typeFilter = GUILayout.Toolbar(_typeFilter, TypeFilterLabels, EditorStyles.toolbarButton,
                GUILayout.ExpandWidth(false));
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Expand all", EditorStyles.miniButtonLeft, GUILayout.ExpandWidth(false)))
                SetVisibleExpanded(true);
            if (GUILayout.Button("Collapse all", EditorStyles.miniButtonRight, GUILayout.ExpandWidth(false)))
                SetVisibleExpanded(false);

            GUILayout.Space(6f);
            if (GUILayout.Button(new GUIContent("Sort", "Sort by type, then by difficulty."),
                    EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
            {
                SortEncounters();
            }

            GUILayout.Space(6f);
            if (GUILayout.Button(new GUIContent("Open builder", "Build encounters by clicking enemies."),
                    EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
            {
                EncounterBuilderWindow.Open((EncounterDatabase)target, -1);
                GUIUtility.ExitGUI();
            }

            GUILayout.FlexibleSpace();
            GUILayout.Label(_encounters.arraySize == 1 ? "1 encounter" : _encounters.arraySize + " encounters",
                EditorStyles.miniLabel);
            GUILayout.Space(6f);

            if (GUILayout.Button("+ Add encounter", EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                AddEncounter();
            EditorGUILayout.EndHorizontal();
        }

        private void SetVisibleExpanded(bool expanded)
        {
            for (int i = 0; i < _encounters.arraySize; i++)
            {
                SerializedProperty encounter = _encounters.GetArrayElementAtIndex(i);
                if (PassesTypeFilter(encounter) && MatchesSearch(encounter))
                    encounter.isExpanded = expanded;
            }
        }

        private void SortEncounters()
        {
            int count = _encounters.arraySize;
            List<int> sorted = Enumerable.Range(0, count)
                .Select(i => _encounters.GetArrayElementAtIndex(i))
                .Select((encounter, i) => new
                {
                    Index = i,
                    Type = GetEncounterType(encounter),
                    Min = encounter.FindPropertyRelative("DifficultyMin").floatValue,
                    Max = encounter.FindPropertyRelative("DifficultyMax").floatValue
                })
                .OrderBy(item => item.Type)
                .ThenBy(item => item.Min)
                .ThenBy(item => item.Max)
                .ThenBy(item => item.Index)
                .Select(item => item.Index)
                .ToList();

            // current[position] is the original index of the encounter now at that position.
            List<int> current = Enumerable.Range(0, count).ToList();
            for (int target = 0; target < count; target++)
            {
                int position = current.IndexOf(sorted[target]);
                if (position == target)
                    continue;

                _encounters.MoveArrayElement(position, target);
                int moved = current[position];
                current.RemoveAt(position);
                current.Insert(target, moved);
            }

            FinishStructuralChange();
        }

        private void AddEncounter()
        {
            int index = _encounters.arraySize;
            _encounters.InsertArrayElementAtIndex(index);

            // Inserting copies the last encounter, so reset everything to a blank one.
            SerializedProperty encounter = _encounters.GetArrayElementAtIndex(index);
            encounter.FindPropertyRelative("encounterName").stringValue = "";
            encounter.FindPropertyRelative("startingCombat").boolValue = false;
            encounter.FindPropertyRelative("DifficultyMin").floatValue = 0f;
            encounter.FindPropertyRelative("DifficultyMax").floatValue = 0f;
            encounter.FindPropertyRelative("EncounterType").intValue =
                _typeFilter > 0 ? (int)EnemyTypes[_typeFilter - 1] : (int)EnemyType.Normal;
            encounter.FindPropertyRelative("PerlinNoiseSeed").intValue = 0;
            encounter.FindPropertyRelative("enemies").ClearArray();
            encounter.FindPropertyRelative("timedSpawns").ClearArray();
            encounter.FindPropertyRelative("environmentPassives").ClearArray();
            encounter.FindPropertyRelative("rewards").ClearArray();
            encounter.FindPropertyRelative("maps").ClearArray();
            encounter.isExpanded = true;

            // Otherwise a search could hide the encounter you just made.
            _search = "";
            FinishStructuralChange();
        }

        // Applies an add, remove or reorder and restarts the GUI pass, since the rest of this pass
        // was laid out for the old list.
        private void FinishStructuralChange()
        {
            serializedObject.ApplyModifiedProperties();
            _lists.Clear();
            GUIUtility.ExitGUI();
        }

        // ---------- Groups and encounters ----------

        private void DrawGroups()
        {
            bool searching = !string.IsNullOrWhiteSpace(_search);
            bool anyShown = false;

            foreach (EnemyType type in EnemyTypes)
            {
                if (_typeFilter > 0 && EnemyTypes[_typeFilter - 1] != type)
                    continue;

                List<int> ofType = new List<int>();
                List<int> shown = new List<int>();
                for (int i = 0; i < _encounters.arraySize; i++)
                {
                    SerializedProperty encounter = _encounters.GetArrayElementAtIndex(i);
                    if (GetEncounterType(encounter) != type)
                        continue;

                    ofType.Add(i);
                    if (MatchesSearch(encounter))
                        shown.Add(i);
                }

                if (searching && shown.Count == 0)
                    continue;

                anyShown = true;
                DrawGroupHeader(type, shown.Count, ofType.Count, searching);

                if (ofType.Count == 0)
                    EditorGUILayout.HelpBox("No " + type + " encounters, so " + type +
                                            " map nodes will be skipped.", MessageType.Warning);
                else if (shown.Count == 0)
                    EditorGUILayout.LabelField("None", _hintStyle);

                foreach (int index in shown)
                    DrawEncounter(index);

                EditorGUILayout.Space(6);
            }

            if (!anyShown)
                EditorGUILayout.HelpBox("No encounters match \"" + _search + "\".", MessageType.None);
        }

        private void DrawGroupHeader(EnemyType type, int shown, int total, bool searching)
        {
            Rect rect = EditorGUILayout.GetControlRect(false, 22f);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y + 5f, 4f, 13f), GetTypeColor(type));
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), new Color(0.5f, 0.5f, 0.5f, 0.35f));

            string count = searching ? shown + " of " + total : total.ToString();
            GUI.Label(new Rect(rect.x + 10f, rect.y, rect.width - 10f, rect.height),
                type + "  <color=" + DetailColor + ">" + count + "</color>", _groupStyle);
        }

        private void DrawEncounter(int index)
        {
            SerializedProperty encounter = _encounters.GetArrayElementAtIndex(index);
            List<string> problems = GetProblems(encounter);

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            Rect header = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight + 2f);
            const float buttonWidth = 24f;
            Rect deleteRect = new Rect(header.xMax - buttonWidth, header.y, buttonWidth, header.height);
            Rect duplicateRect = new Rect(deleteRect.x - buttonWidth - 2f, header.y, buttonWidth, header.height);
            Rect editRect = new Rect(duplicateRect.x - buttonWidth - 2f, header.y, buttonWidth, header.height);
            Rect warningRect = new Rect(editRect.x - 22f, header.y, 20f, header.height);
            Rect foldoutRect = new Rect(header.x + 4f, header.y, warningRect.x - header.x - 6f, header.height);

            encounter.isExpanded = EditorGUI.Foldout(foldoutRect, encounter.isExpanded,
                new GUIContent(BuildSummary(encounter), problems.Count > 0 ? string.Join("\n", problems) : null),
                true, _summaryStyle);

            if (problems.Count > 0)
                GUI.Label(warningRect, new GUIContent(_warningContent.image, string.Join("\n", problems)));

            if (GUI.Button(editRect, _editContent, EditorStyles.miniButton))
            {
                EncounterBuilderWindow.Open((EncounterDatabase)target, index);
                GUIUtility.ExitGUI();
            }

            if (GUI.Button(duplicateRect, _duplicateContent, EditorStyles.miniButton))
            {
                _encounters.InsertArrayElementAtIndex(index);
                _encounters.GetArrayElementAtIndex(index + 1).isExpanded = true;
                FinishStructuralChange();
            }

            if (GUI.Button(deleteRect, _deleteContent, EditorStyles.miniButton))
            {
                _encounters.DeleteArrayElementAtIndex(index);
                FinishStructuralChange();
            }

            if (encounter.isExpanded)
            {
                EditorGUILayout.Space(2);
                DrawEncounterBody(encounter);
                EditorGUILayout.Space(2);
            }

            EditorGUILayout.EndVertical();

            Rect box = GUILayoutUtility.GetLastRect();
            EditorGUI.DrawRect(new Rect(box.x, box.y, 3f, box.height), GetTypeColor(GetEncounterType(encounter)));
        }

        private void DrawEncounterBody(SerializedProperty encounter)
        {
            EditorGUILayout.PropertyField(encounter.FindPropertyRelative("encounterName"), new GUIContent("Name"));
            EditorGUILayout.PropertyField(encounter.FindPropertyRelative("EncounterType"), new GUIContent("Type"));
            EditorGUILayout.PropertyField(encounter.FindPropertyRelative("startingCombat"),
                new GUIContent("Starting Combat", "Only starting combats show up on the run's first fight, and later " +
                                                  "fights leave them out."));
            DrawDifficultyRow(encounter);

            EditorGUILayout.Space(4);
            GetList(encounter, "enemies").DoLayoutList();
            GetList(encounter, "timedSpawns").DoLayoutList();
            GetList(encounter, "maps").DoLayoutList();
            GetList(encounter, "environmentPassives").DoLayoutList();
            GetList(encounter, "rewards").DoLayoutList();
        }

        private void DrawDifficultyRow(SerializedProperty encounter)
        {
            Rect row = EditorGUILayout.GetControlRect();
            row = EditorGUI.PrefixLabel(row, new GUIContent("Difficulty",
                "This encounter can be picked when the encounter difficulty is within this range."));

            int indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;

            const float dashWidth = 16f;
            float fieldWidth = (row.width - dashWidth) / 2f;
            EditorGUI.PropertyField(new Rect(row.x, row.y, fieldWidth, row.height),
                encounter.FindPropertyRelative("DifficultyMin"), GUIContent.none);
            GUI.Label(new Rect(row.x + fieldWidth, row.y, dashWidth, row.height), "–", EditorStyles.centeredGreyMiniLabel);
            EditorGUI.PropertyField(new Rect(row.x + fieldWidth + dashWidth, row.y, fieldWidth, row.height),
                encounter.FindPropertyRelative("DifficultyMax"), GUIContent.none);

            EditorGUI.indentLevel = indent;
        }

        // ---------- Summary, search and problems ----------

        private string BuildSummary(SerializedProperty encounter)
        {
            List<string> enemies = ReadStrings(encounter.FindPropertyRelative("enemies"));
            string enemyText = enemies.Count == 0 ? "<i>No enemies</i>" : CountNames(enemies);
            // A named encounter leads with its name, and its enemies follow in plain text.
            string name = encounter.FindPropertyRelative("encounterName").stringValue;
            string title = string.IsNullOrWhiteSpace(name)
                ? "<b>" + enemyText + "</b>"
                : "<b>" + name + "</b>  " + enemyText;

            List<string> details = new List<string>();
            if (encounter.FindPropertyRelative("startingCombat").boolValue)
                details.Add("starting combat");
            float min = encounter.FindPropertyRelative("DifficultyMin").floatValue;
            float max = encounter.FindPropertyRelative("DifficultyMax").floatValue;
            details.Add("difficulty " + min.ToString("0.##") + "–" + max.ToString("0.##"));
            string timedSpawns = DataInspectorKit.DescribeTimedSpawns(
                DataInspectorKit.ReadTimedSpawns(encounter.FindPropertyRelative("timedSpawns")));
            if (timedSpawns.Length > 0)
                details.Add("then " + timedSpawns);

            int maps = encounter.FindPropertyRelative("maps").arraySize;
            details.Add(maps == 0 ? "default board" : maps == 1 ? "1 map" : maps + " maps");

            List<string> passives = ReadStrings(encounter.FindPropertyRelative("environmentPassives"));
            if (passives.Count > 0)
                details.Add(string.Join(", ", passives));

            int rewards = encounter.FindPropertyRelative("rewards").arraySize;
            if (rewards > 0)
                details.Add(rewards == 1 ? "1 reward" : rewards + " rewards");

            return title + "   <color=" + DetailColor + ">" + string.Join("  ·  ", details) + "</color>";
        }

        private static string CountNames(List<string> names)
        {
            return DataInspectorKit.CountNames(names);
        }

        private bool MatchesSearch(SerializedProperty encounter)
        {
            if (string.IsNullOrWhiteSpace(_search))
                return true;

            List<string> haystack = new List<string>
            {
                GetEncounterType(encounter).ToString(),
                encounter.FindPropertyRelative("encounterName").stringValue
            };
            haystack.AddRange(ReadStrings(encounter.FindPropertyRelative("enemies")));
            haystack.AddRange(DataInspectorKit.ReadTimedSpawns(encounter.FindPropertyRelative("timedSpawns"))
                .Select(spawn => spawn.enemy));
            haystack.AddRange(ReadStrings(encounter.FindPropertyRelative("environmentPassives")));

            SerializedProperty maps = encounter.FindPropertyRelative("maps");
            for (int i = 0; i < maps.arraySize; i++)
            {
                UnityEngine.Object map = maps.GetArrayElementAtIndex(i).objectReferenceValue;
                if (map != null)
                    haystack.Add(map.name);
            }

            SerializedProperty rewards = encounter.FindPropertyRelative("rewards");
            for (int i = 0; i < rewards.arraySize; i++)
            {
                SerializedProperty reward = rewards.GetArrayElementAtIndex(i);
                haystack.Add(((EncounterResultType)reward.FindPropertyRelative("type").intValue).ToString());
                haystack.Add(reward.FindPropertyRelative("cardDefinitionId").stringValue);
            }

            string[] terms = _search.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            return terms.All(term => haystack.Any(text =>
                !string.IsNullOrEmpty(text) && text.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        private bool PassesTypeFilter(SerializedProperty encounter)
        {
            return _typeFilter == 0 || GetEncounterType(encounter) == EnemyTypes[_typeFilter - 1];
        }

        private List<string> GetProblems(SerializedProperty encounter)
        {
            List<string> problems = new List<string>();

            List<string> enemies = ReadStrings(encounter.FindPropertyRelative("enemies"));
            if (enemies.Count == 0)
                problems.Add("Has no enemies.");
            foreach (string enemy in enemies.Distinct())
            {
                if (string.IsNullOrEmpty(enemy))
                    problems.Add("An enemy slot is empty.");
                else if (_enemyNames.Count > 0 && !_enemyNames.Contains(enemy))
                    problems.Add("\"" + enemy + "\" isn't in the enemies database.");
            }

            List<string> timedEnemies = DataInspectorKit.ReadTimedSpawns(encounter.FindPropertyRelative("timedSpawns"))
                .Select(spawn => spawn.enemy)
                .ToList();
            foreach (string enemy in timedEnemies.Distinct())
            {
                if (string.IsNullOrEmpty(enemy))
                    problems.Add("A timed spawn has no enemy.");
                else if (_enemyNames.Count > 0 && !_enemyNames.Contains(enemy))
                    problems.Add("Timed spawn \"" + enemy + "\" isn't in the enemies database.");
            }

            float min = encounter.FindPropertyRelative("DifficultyMin").floatValue;
            float max = encounter.FindPropertyRelative("DifficultyMax").floatValue;
            if (min > max)
                problems.Add("Difficulty min is above max, so this encounter can never be picked.");

            foreach (string passive in ReadStrings(encounter.FindPropertyRelative("environmentPassives")))
            {
                if (string.IsNullOrEmpty(passive))
                    problems.Add("A passive slot is empty.");
                else if (!_passiveNames.Contains(passive))
                    problems.Add("\"" + passive + "\" isn't a known environment passive.");
            }

            SerializedProperty maps = encounter.FindPropertyRelative("maps");
            for (int i = 0; i < maps.arraySize; i++)
            {
                if (maps.GetArrayElementAtIndex(i).objectReferenceValue == null)
                {
                    problems.Add("A map slot is empty.");
                    break;
                }
            }

            SerializedProperty rewards = encounter.FindPropertyRelative("rewards");
            for (int i = 0; i < rewards.arraySize; i++)
            {
                if (!ReadReward(rewards.GetArrayElementAtIndex(i)).TryValidate(out string error))
                    problems.Add(error);
            }

            return problems;
        }

        // ---------- Lists ----------

        private ReorderableList GetList(SerializedProperty encounter, string field)
        {
            SerializedProperty array = encounter.FindPropertyRelative(field);
            if (_lists.TryGetValue(array.propertyPath, out ReorderableList cached))
            {
                cached.serializedProperty = array;
                return cached;
            }

            ReorderableList list = new ReorderableList(serializedObject, array, true, true, false, false)
            {
                headerHeight = EditorGUIUtility.singleLineHeight + 4f,
                elementHeight = EditorGUIUtility.singleLineHeight + 4f,
                footerHeight = 0f
            };

            switch (field)
            {
                case "enemies":
                    SetUpPickerList(list, "Enemies", "Enemy", _enemyOptions, _enemyNames, "(choose an enemy)",
                        "None. Press + to add an enemy.");
                    break;
                case "environmentPassives":
                    SetUpPickerList(list, "Environment Passives", "Passive", _passiveOptions, _passiveNames,
                        "(choose a passive)", "None");
                    break;
                case "timedSpawns":
                    SetUpTimedSpawnList(list);
                    break;
                case "rewards":
                    SetUpRewardList(list);
                    break;
                case "maps":
                    SetUpMapList(list);
                    break;
            }

            _lists[array.propertyPath] = list;
            return list;
        }

        private void SetUpPickerList(ReorderableList list, string title, string pickerTitle,
            List<PickerOption> options, HashSet<string> known, string emptyValueLabel, string emptyListLabel)
        {
            list.drawHeaderCallback = rect => DrawListHeader(rect, list, title, addRect =>
            {
                string path = list.serializedProperty.propertyPath;
                ShowPicker(addRect, pickerTitle, options,
                    value => AppendElement(path, element => element.stringValue = value));
            });

            list.drawElementCallback = (rect, index, active, focused) =>
                DrawElementRow(rect, list, index, (contentRect, element) =>
                    DrawPicker(contentRect, element, pickerTitle, options, known, emptyValueLabel));

            list.drawNoneElementCallback = rect => EditorGUI.LabelField(rect, emptyListLabel, _hintStyle);
        }

        private void SetUpTimedSpawnList(ReorderableList list)
        {
            list.drawHeaderCallback = rect => DrawListHeader(rect, list, "Timed Spawns", addRect =>
            {
                string path = list.serializedProperty.propertyPath;
                // A new spawn comes a few turns after the last one, which is usually the next wave.
                SerializedProperty array = list.serializedProperty;
                int afterTurns = array.arraySize > 0
                    ? array.GetArrayElementAtIndex(array.arraySize - 1).FindPropertyRelative("afterTurns").intValue + 3
                    : 3;

                ShowPicker(addRect, "Enemy", _enemyOptions, value => AppendElement(path, element =>
                {
                    element.FindPropertyRelative("enemy").stringValue = value;
                    element.FindPropertyRelative("count").intValue = 1;
                    element.FindPropertyRelative("afterTurns").intValue = afterTurns;
                }));
            });

            list.drawElementCallback = (rect, index, active, focused) =>
                DrawElementRow(rect, list, index, DrawTimedSpawn);

            list.drawNoneElementCallback = rect =>
                EditorGUI.LabelField(rect, "None. Press + to bring in more enemies partway through.", _hintStyle);
        }

        // [enemy] × [count]  after [turns] turns
        private void DrawTimedSpawn(Rect rect, SerializedProperty spawn)
        {
            const float timesWidth = 14f;
            const float numberWidth = 36f;
            const float afterWidth = 34f;
            const float turnsWidth = 34f;
            float enemyWidth = rect.width - timesWidth - numberWidth - afterWidth - numberWidth - turnsWidth - 16f;

            Rect enemyRect = new Rect(rect.x, rect.y, enemyWidth, rect.height);
            Rect timesRect = new Rect(enemyRect.xMax + 4f, rect.y, timesWidth, rect.height);
            Rect countRect = new Rect(timesRect.xMax, rect.y, numberWidth, rect.height);
            Rect afterRect = new Rect(countRect.xMax + 4f, rect.y, afterWidth, rect.height);
            Rect turnsRect = new Rect(afterRect.xMax, rect.y, numberWidth, rect.height);
            Rect turnsLabelRect = new Rect(turnsRect.xMax + 4f, rect.y, turnsWidth, rect.height);

            DrawPicker(enemyRect, spawn.FindPropertyRelative("enemy"), "Enemy", _enemyOptions, _enemyNames,
                "(choose an enemy)");

            EditorGUI.LabelField(timesRect, "×", _hintStyle);
            SerializedProperty count = spawn.FindPropertyRelative("count");
            count.intValue = Mathf.Max(1, EditorGUI.IntField(countRect, count.intValue));

            EditorGUI.LabelField(afterRect, "after", _hintStyle);
            SerializedProperty afterTurns = spawn.FindPropertyRelative("afterTurns");
            afterTurns.intValue = Mathf.Max(1, EditorGUI.IntField(turnsRect, afterTurns.intValue));
            EditorGUI.LabelField(turnsLabelRect, afterTurns.intValue == 1 ? "turn" : "turns", _hintStyle);
        }

        private void SetUpRewardList(ReorderableList list)
        {
            list.drawHeaderCallback = rect => DrawListHeader(rect, list, "Rewards", addRect =>
            {
                string path = list.serializedProperty.propertyPath;
                GenericMenu menu = new GenericMenu();
                foreach (EncounterResultType type in Enum.GetValues(typeof(EncounterResultType)))
                {
                    EncounterResultType rewardType = type;
                    menu.AddItem(new GUIContent(ObjectNames.NicifyVariableName(type.ToString())), false, () =>
                        AppendElement(path, element =>
                        {
                            element.FindPropertyRelative("type").intValue = (int)rewardType;
                            element.FindPropertyRelative("amount").floatValue =
                                rewardType == EncounterResultType.Card ? 1f : 0f;
                            element.FindPropertyRelative("cardDefinitionId").stringValue = "";
                        }));
                }

                menu.DropDown(addRect);
            });

            list.drawElementCallback = (rect, index, active, focused) =>
                DrawElementRow(rect, list, index, DrawReward);

            list.drawNoneElementCallback = rect =>
                EditorGUI.LabelField(rect, "None (map-node gold is added separately)", _hintStyle);
        }

        private void SetUpMapList(ReorderableList list)
        {
            list.drawHeaderCallback = rect =>
            {
                DrawListHeader(rect, list, "Maps", addRect =>
                {
                    string path = list.serializedProperty.propertyPath;
                    AppendElement(path, element => element.objectReferenceValue = null);
                });
                HandleMapDrop(rect, list);
            };

            list.drawElementCallback = (rect, index, active, focused) =>
                DrawElementRow(rect, list, index, (contentRect, element) =>
                    EditorGUI.ObjectField(contentRect, element, typeof(BoardMap), GUIContent.none));

            list.drawNoneElementCallback = rect =>
                EditorGUI.LabelField(rect, "Default board. Drop BoardMap assets on this header to add them.", _hintStyle);
        }

        private void DrawListHeader(Rect rect, ReorderableList list, string title, Action<Rect> onAdd)
        {
            const float addWidth = 24f;
            Rect addRect = new Rect(rect.xMax - addWidth, rect.y + 1f, addWidth, rect.height - 2f);
            Rect labelRect = new Rect(rect.x, rect.y, rect.width - addWidth - 4f, rect.height);

            int count = list.serializedProperty.arraySize;
            string label = count > 0 ? title + "  <color=" + DetailColor + ">" + count + "</color>" : title;
            GUI.Label(labelRect, label, _listHeaderStyle);

            if (GUI.Button(addRect, _addContent, EditorStyles.miniButton))
                onAdd(addRect);
        }

        private void DrawElementRow(Rect rect, ReorderableList list, int index, Action<Rect, SerializedProperty> drawContent)
        {
            rect.y += 2f;
            rect.height = EditorGUIUtility.singleLineHeight;

            const float removeWidth = 24f;
            Rect removeRect = new Rect(rect.xMax - removeWidth, rect.y, removeWidth, rect.height);
            Rect contentRect = new Rect(rect.x, rect.y, rect.width - removeWidth - 4f, rect.height);

            SerializedProperty array = list.serializedProperty;
            drawContent(contentRect, array.GetArrayElementAtIndex(index));

            if (GUI.Button(removeRect, _removeContent, EditorStyles.miniButton))
            {
                array.DeleteArrayElementAtIndex(index);
                FinishStructuralChange();
            }
        }

        private void DrawReward(Rect rect, SerializedProperty reward)
        {
            SerializedProperty type = reward.FindPropertyRelative("type");
            SerializedProperty amount = reward.FindPropertyRelative("amount");

            const float typeWidth = 92f;
            const float amountWidth = 56f;
            Rect typeRect = new Rect(rect.x, rect.y, typeWidth, rect.height);
            Rect amountRect = new Rect(typeRect.xMax + 4f, rect.y, amountWidth, rect.height);
            Rect restRect = new Rect(amountRect.xMax + 4f, rect.y, rect.xMax - amountRect.xMax - 4f, rect.height);

            EditorGUI.PropertyField(typeRect, type, GUIContent.none);
            EditorGUI.PropertyField(amountRect, amount, GUIContent.none);

            switch ((EncounterResultType)type.intValue)
            {
                case EncounterResultType.Card:
                    DrawPicker(restRect, reward.FindPropertyRelative("cardDefinitionId"), "Card", _cardOptions,
                        _cardIds, "(choose a card)");
                    break;
                case EncounterResultType.Money:
                    EditorGUI.LabelField(restRect, "gold", _hintStyle);
                    break;
                case EncounterResultType.Health:
                    EditorGUI.LabelField(restRect, "HP (negative to lose HP)", _hintStyle);
                    break;
                case EncounterResultType.MaxHealth:
                    EditorGUI.LabelField(restRect, "max HP", _hintStyle);
                    break;
            }
        }

        private void HandleMapDrop(Rect rect, ReorderableList list)
        {
            Event current = Event.current;
            if ((current.type != EventType.DragUpdated && current.type != EventType.DragPerform) ||
                !rect.Contains(current.mousePosition))
            {
                return;
            }

            BoardMap[] maps = DragAndDrop.objectReferences.OfType<BoardMap>().ToArray();
            if (maps.Length == 0)
                return;

            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (current.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                SerializedProperty array = list.serializedProperty;
                foreach (BoardMap map in maps)
                {
                    array.InsertArrayElementAtIndex(array.arraySize);
                    array.GetArrayElementAtIndex(array.arraySize - 1).objectReferenceValue = map;
                }

                serializedObject.ApplyModifiedProperties();
            }

            current.Use();
        }

        // ---------- Pickers ----------

        private void DrawPicker(Rect rect, SerializedProperty property, string title, List<PickerOption> options,
            HashSet<string> known, string emptyLabel)
        {
            string value = property.stringValue;
            bool empty = string.IsNullOrEmpty(value);
            bool missing = !empty && known.Count > 0 && !known.Contains(value);

            string label = empty ? emptyLabel : value;
            if (!empty && !missing)
            {
                foreach (PickerOption option in options)
                {
                    if (option.Value == value)
                    {
                        label = option.Label;
                        break;
                    }
                }
            }
            else if (missing)
            {
                label = value + "  (not found)";
            }

            Color previous = GUI.backgroundColor;
            if (empty || missing)
                GUI.backgroundColor = ProblemTint;

            if (EditorGUI.DropdownButton(rect, new GUIContent(label), FocusType.Keyboard))
            {
                string path = property.propertyPath;
                ShowPicker(rect, title, options, picked => SetString(path, picked));
            }

            GUI.backgroundColor = previous;
        }

        private void ShowPicker(Rect rect, string title, List<PickerOption> options, Action<string> onPicked)
        {
            new PickerDropdown(title, options, onPicked).Show(rect);
        }

        // Pickers report back outside the inspector's GUI pass, so they write through a fresh lookup.
        private void SetString(string path, string value)
        {
            if (target == null)
                return;

            serializedObject.Update();
            SerializedProperty property = serializedObject.FindProperty(path);
            if (property == null)
                return;

            property.stringValue = value;
            serializedObject.ApplyModifiedProperties();
            Repaint();
        }

        private void AppendElement(string arrayPath, Action<SerializedProperty> initialize)
        {
            if (target == null)
                return;

            serializedObject.Update();
            SerializedProperty array = serializedObject.FindProperty(arrayPath);
            if (array == null)
                return;

            array.InsertArrayElementAtIndex(array.arraySize);
            initialize(array.GetArrayElementAtIndex(array.arraySize - 1));
            serializedObject.ApplyModifiedProperties();
            _lists.Clear();
            Repaint();
        }

        private sealed class PickerDropdown : AdvancedDropdown
        {
            private readonly string _title;
            private readonly List<PickerOption> _options;
            private readonly Action<string> _onPicked;

            public PickerDropdown(string title, List<PickerOption> options, Action<string> onPicked)
                : base(new AdvancedDropdownState())
            {
                _title = title;
                _options = options;
                _onPicked = onPicked;
                minimumSize = new Vector2(240f, 300f);
            }

            protected override AdvancedDropdownItem BuildRoot()
            {
                AdvancedDropdownItem root = new AdvancedDropdownItem(_title);
                for (int i = 0; i < _options.Count; i++)
                    root.AddChild(new AdvancedDropdownItem(_options[i].Label) { id = i });

                if (_options.Count == 0)
                    root.AddChild(new AdvancedDropdownItem("Nothing to pick from") { id = -1, enabled = false });

                return root;
            }

            protected override void ItemSelected(AdvancedDropdownItem item)
            {
                if (item.id >= 0 && item.id < _options.Count)
                    _onPicked(_options[item.id].Value);
            }
        }

        private void LoadPickerOptions()
        {
            _enemyOptions = new List<PickerOption>();
            _enemyNames = new HashSet<string>();
            List<(string name, EnemyType type)> enemies = new List<(string, EnemyType)>();
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(EnemiesData)))
            {
                EnemiesData database = AssetDatabase.LoadAssetAtPath<EnemiesData>(AssetDatabase.GUIDToAssetPath(guid));
                if (database == null)
                    continue;

                SerializedProperty entries = new SerializedObject(database).FindProperty("enemies");
                if (entries == null)
                    continue;

                for (int i = 0; i < entries.arraySize; i++)
                {
                    SerializedProperty entry = entries.GetArrayElementAtIndex(i);
                    string name = entry.FindPropertyRelative("enemyName").stringValue;
                    if (string.IsNullOrEmpty(name) || !_enemyNames.Add(name))
                        continue;

                    enemies.Add((name, (EnemyType)entry.FindPropertyRelative("enemyType").intValue));
                }
            }

            foreach ((string name, EnemyType type) in enemies.OrderBy(enemy => enemy.type).ThenBy(enemy => enemy.name))
                _enemyOptions.Add(new PickerOption(name, type == EnemyType.Normal ? name : name + " (" + type + ")"));

            _passiveNames = new HashSet<string>(PassiveData.Names);
            _passiveOptions = _passiveNames.OrderBy(name => name).Select(name => new PickerOption(name, name)).ToList();

            _cardOptions = new List<PickerOption>();
            _cardIds = new HashSet<string>();
            try
            {
                foreach (KeyValuePair<string, CardDefinition> pair in CardDefinitionRegistry.Definitions)
                {
                    string displayName = pair.Value.DisplayName;
                    string label = string.IsNullOrEmpty(displayName) || displayName == pair.Key
                        ? pair.Key
                        : displayName + " (" + pair.Key + ")";
                    _cardOptions.Add(new PickerOption(pair.Key, label));
                    _cardIds.Add(pair.Key);
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Encounter inspector couldn't list cards: " + exception.Message);
            }

            _cardOptions = _cardOptions.OrderBy(option => option.Label).ToList();
        }

        // ---------- Helpers ----------

        private static EnemyType GetEncounterType(SerializedProperty encounter)
        {
            return (EnemyType)encounter.FindPropertyRelative("EncounterType").intValue;
        }

        private static Color GetTypeColor(EnemyType type)
        {
            return DataInspectorKit.EnemyTypeColor(type);
        }

        private static List<string> ReadStrings(SerializedProperty array)
        {
            List<string> values = new List<string>();
            if (array == null)
                return values;

            for (int i = 0; i < array.arraySize; i++)
                values.Add(array.GetArrayElementAtIndex(i).stringValue);

            return values;
        }

        private static EncounterResult ReadReward(SerializedProperty reward)
        {
            return new EncounterResult
            {
                type = (EncounterResultType)reward.FindPropertyRelative("type").intValue,
                amount = reward.FindPropertyRelative("amount").floatValue,
                cardDefinitionId = reward.FindPropertyRelative("cardDefinitionId").stringValue
            };
        }

        private void EnsureStyles()
        {
            if (_summaryStyle != null)
                return;

            _summaryStyle = new GUIStyle(EditorStyles.foldout) { richText = true, clipping = TextClipping.Clip };
            _groupStyle = new GUIStyle(EditorStyles.boldLabel) { richText = true, fontSize = 13 };
            _listHeaderStyle = new GUIStyle(EditorStyles.label) { richText = true };
            _hintStyle = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = new Color(0.55f, 0.55f, 0.55f) } };

            _addContent = Icon("Toolbar Plus", "+", "Add");
            _removeContent = Icon("Toolbar Minus", "−", "Remove");
            _editContent = Icon("editicon.sml", "…", "Edit in the Encounter Builder");
            _duplicateContent = Icon("TreeEditor.Duplicate", "⧉", "Duplicate this encounter");
            _deleteContent = Icon("TreeEditor.Trash", "✕", "Delete this encounter (Ctrl+Z to undo)");
            _warningContent = Icon("console.warnicon.sml", "!", "");
        }

        private static GUIContent Icon(string iconName, string fallbackText, string tooltip)
        {
            // IconContent picks the dark-skin version of the icon when the editor is dark.
            Texture image = EditorGUIUtility.IconContent(iconName)?.image;
            return image != null ? new GUIContent(image, tooltip) : new GUIContent(fallbackText, tooltip);
        }
    }
}
