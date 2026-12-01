using System;
using System.Collections.Generic;
using System.Linq;
using Entities.Enemies;
using ScriptableObjects;
using UnityEditor;
using UnityEngine;

namespace GridRoguelike.EditorTools
{
    // Enemies grouped by type, each folding down to its name, prefab and how many encounters use it.
    // Renaming an enemy also renames it in every encounter, since encounters refer to enemies by name.
    [CustomEditor(typeof(EnemiesData))]
    public class EnemiesDataEditor : Editor
    {
        private static readonly EnemyType[] EnemyTypes = (EnemyType[])Enum.GetValues(typeof(EnemyType));

        private DataListView _view;
        private List<SerializedObject> _encounterDatabases = new List<SerializedObject>();
        private readonly Dictionary<string, int> _encountersUsing = new Dictionary<string, int>();
        private Dictionary<string, int> _nameCounts = new Dictionary<string, int>();

        private void OnEnable()
        {
            _encounterDatabases = AssetDatabase.FindAssets("t:" + nameof(EncounterDatabase))
                .Select(guid => AssetDatabase.LoadAssetAtPath<EncounterDatabase>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(database => database != null)
                .Select(database => new SerializedObject(database))
                .ToList();

            _view = new DataListView(serializedObject, "enemies")
            {
                ItemName = "enemy",
                ItemNamePlural = "enemies",
                GroupNames = EnemyTypes.Select(type => type.ToString()).ToArray(),
                GetGroup = element => Array.IndexOf(EnemyTypes, GetEnemyType(element)),
                GetGroupColor = group => DataInspectorKit.EnemyTypeColor(EnemyTypes[group]),
                GetStripColor = element => DataInspectorKit.EnemyTypeColor(GetEnemyType(element)),
                GetSortKey = element => DataInspectorKit.ReadString(element, "enemyName"),
                GetSearchText = element => new[]
                {
                    DataInspectorKit.ReadString(element, "enemyName"),
                    GetEnemyType(element).ToString(),
                    element.FindPropertyRelative("enemyPrefab").objectReferenceValue?.name
                },
                DrawRow = DrawSummary,
                DrawBody = DrawBody,
                GetProblems = GetProblems,
                ResetNewItem = element =>
                {
                    element.FindPropertyRelative("enemyName").stringValue = "";
                    element.FindPropertyRelative("enemyPrefab").objectReferenceValue = null;
                    element.FindPropertyRelative("enemyType").intValue = (int)EnemyType.Normal;
                    element.FindPropertyRelative("enemyIconPrefab").objectReferenceValue = null;
                },
                DropHint = "Drop enemy prefabs here to add them",
                AcceptsDrop = dropped => dropped is GameObject gameObject && PrefabUtility.IsPartOfPrefabAsset(gameObject),
                OnDrop = AddDroppedPrefabs
            };
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            _nameCounts = DataInspectorKit.CountValues(serializedObject.FindProperty("enemies"), "enemyName");
            CountEncounterUsage();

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
        }

        private void DrawSummary(Rect rect, SerializedProperty element)
        {
            float x = rect.x;
            Sprite icon = element.FindPropertyRelative("enemyIconPrefab").objectReferenceValue as Sprite;
            if (icon != null)
            {
                DataInspectorKit.DrawSprite(new Rect(x, rect.y + (rect.height - 18f) / 2f, 18f, 18f), icon);
                x += 22f;
            }

            string name = DataInspectorKit.ReadString(element, "enemyName");
            UnityEngine.Object prefab = element.FindPropertyRelative("enemyPrefab").objectReferenceValue;
            int used = !string.IsNullOrEmpty(name) && _encountersUsing.TryGetValue(name, out int count) ? count : 0;

            string details = (prefab != null ? prefab.name : "no prefab") + "  ·  " +
                             (used == 0 ? "not in any encounter" : used == 1 ? "in 1 encounter" : "in " + used + " encounters");
            string title = string.IsNullOrEmpty(name) ? "<i>Unnamed</i>" : name;

            GUI.Label(new Rect(x, rect.y, rect.xMax - x, rect.height),
                "<b>" + title + "</b>   " + DataInspectorKit.Gray(details), DataInspectorKit.RichLabel);
        }

        private void DrawBody(SerializedProperty element)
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

            EditorGUILayout.PropertyField(element.FindPropertyRelative("enemyType"), new GUIContent("Type"));
            EditorGUILayout.PropertyField(element.FindPropertyRelative("enemyPrefab"), new GUIContent("Prefab"));
            EditorGUILayout.PropertyField(element.FindPropertyRelative("enemyIconPrefab"), new GUIContent("Icon"));

            EnemyBrainData brain = EnemyBrainCatalog.FindBrainOn(
                element.FindPropertyRelative("enemyPrefab").objectReferenceValue as GameObject);
            if (brain != null &&
                GUILayout.Button(new GUIContent("Edit brain: " + brain.name, "Open this enemy's brain in the Enemy Brain Graph.")))
            {
                EnemyBrainGraphWindow.OpenBrain(brain);
                GUIUtility.ExitGUI();
            }
        }

        private List<string> GetProblems(SerializedProperty element)
        {
            List<string> problems = new List<string>();
            string name = DataInspectorKit.ReadString(element, "enemyName");

            if (string.IsNullOrEmpty(name))
                problems.Add("Has no name, so encounters can't use it.");
            else if (_nameCounts.TryGetValue(name, out int count) && count > 1)
                problems.Add("Another enemy is also called \"" + name + "\". The game uses the last one.");

            if (element.FindPropertyRelative("enemyPrefab").objectReferenceValue == null)
                problems.Add("Has no prefab, so it can't spawn.");

            return problems;
        }

        private void AddDroppedPrefabs(SerializedProperty array, List<UnityEngine.Object> dropped)
        {
            HashSet<UnityEngine.Object> existing = new HashSet<UnityEngine.Object>();
            for (int i = 0; i < array.arraySize; i++)
                existing.Add(array.GetArrayElementAtIndex(i).FindPropertyRelative("enemyPrefab").objectReferenceValue);

            foreach (GameObject prefab in dropped.OfType<GameObject>())
            {
                if (existing.Contains(prefab))
                    continue;

                array.InsertArrayElementAtIndex(array.arraySize);
                SerializedProperty element = array.GetArrayElementAtIndex(array.arraySize - 1);
                element.FindPropertyRelative("enemyName").stringValue = prefab.name;
                element.FindPropertyRelative("enemyPrefab").objectReferenceValue = prefab;
                element.FindPropertyRelative("enemyType").intValue = (int)EnemyType.Normal;
                element.FindPropertyRelative("enemyIconPrefab").objectReferenceValue = null;
                element.isExpanded = true;
                existing.Add(prefab);
            }
        }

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
                    SerializedProperty enemies = encounters.GetArrayElementAtIndex(i).FindPropertyRelative("enemies");
                    HashSet<string> names = new HashSet<string>();
                    for (int j = 0; j < enemies.arraySize; j++)
                        names.Add(enemies.GetArrayElementAtIndex(j).stringValue);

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
                    SerializedProperty enemies = encounters.GetArrayElementAtIndex(i).FindPropertyRelative("enemies");
                    for (int j = 0; j < enemies.arraySize; j++)
                    {
                        SerializedProperty slot = enemies.GetArrayElementAtIndex(j);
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

        private static EnemyType GetEnemyType(SerializedProperty element)
        {
            return (EnemyType)element.FindPropertyRelative("enemyType").intValue;
        }
    }
}
