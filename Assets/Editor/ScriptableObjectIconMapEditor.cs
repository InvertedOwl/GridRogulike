using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace GridRoguelike.EditorTools
{
    // One row per ScriptableObject type: its icon, the script, and whether subclasses share the icon.
    // Drop scripts on it to add them.
    [CustomEditor(typeof(ScriptableObjectIconMap))]
    public class ScriptableObjectIconMapEditor : Editor
    {
        private DataListView _view;
        private readonly Dictionary<MonoScript, int> _scriptCounts = new Dictionary<MonoScript, int>();

        private void OnEnable()
        {
            _view = new DataListView(serializedObject, "entries")
            {
                ItemName = "icon",
                ItemNamePlural = "icons",
                Compact = true,
                RowHeight = 36f,
                CanDuplicate = false,
                GetSortKey = element => GetScript(element)?.name ?? "",
                GetSearchText = element => new[]
                {
                    GetScript(element)?.name,
                    element.FindPropertyRelative("icon").objectReferenceValue?.name
                },
                DrawRow = DrawRow,
                GetProblems = GetProblems,
                ResetNewItem = element =>
                {
                    element.FindPropertyRelative("scriptableObjectScript").objectReferenceValue = null;
                    element.FindPropertyRelative("icon").objectReferenceValue = null;
                    element.FindPropertyRelative("includeDerivedTypes").boolValue = true;
                },
                DropHint = "Drop ScriptableObject scripts here to add them",
                AcceptsDrop = dropped => dropped is MonoScript script && IsScriptableObjectScript(script),
                OnDrop = AddDroppedScripts
            };
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            CountScripts(serializedObject.FindProperty("entries"));

            EditorGUILayout.HelpBox("Assets of these types show this icon in the Project window.", MessageType.None);
            _view.OnGUI();
            serializedObject.ApplyModifiedProperties();
        }

        private void DrawRow(Rect rect, SerializedProperty element)
        {
            SerializedProperty icon = element.FindPropertyRelative("icon");
            DataInspectorKit.DrawTexture(new Rect(rect.x, rect.y + 2f, 32f, 32f), icon.objectReferenceValue as Texture);

            Rect line = DataInspectorKit.CenterLine(new Rect(rect.x + 40f, rect.y, rect.width - 40f, rect.height));
            const float toggleWidth = 92f;
            float fieldWidth = (line.width - toggleWidth - 12f) / 2f;

            EditorGUI.ObjectField(new Rect(line.x, line.y, fieldWidth, line.height),
                element.FindPropertyRelative("scriptableObjectScript"), typeof(MonoScript), GUIContent.none);
            EditorGUI.ObjectField(new Rect(line.x + fieldWidth + 6f, line.y, fieldWidth, line.height),
                icon, typeof(Texture2D), GUIContent.none);

            SerializedProperty derived = element.FindPropertyRelative("includeDerivedTypes");
            EditorGUI.BeginChangeCheck();
            bool include = EditorGUI.ToggleLeft(new Rect(line.xMax - toggleWidth, line.y, toggleWidth, line.height),
                new GUIContent("Subclasses", "Types that inherit from this one use the icon too."), derived.boolValue);
            if (EditorGUI.EndChangeCheck())
                derived.boolValue = include;
        }

        private List<string> GetProblems(SerializedProperty element)
        {
            List<string> problems = new List<string>();
            MonoScript script = GetScript(element);

            if (script == null)
                problems.Add("Has no script.");
            else if (!IsScriptableObjectScript(script))
                problems.Add("\"" + script.name + "\" isn't a ScriptableObject type, so nothing gets this icon.");
            else if (_scriptCounts.TryGetValue(script, out int count) && count > 1)
                problems.Add("\"" + script.name + "\" is listed more than once.");

            if (element.FindPropertyRelative("icon").objectReferenceValue == null)
                problems.Add("Has no icon.");

            return problems;
        }

        private void CountScripts(SerializedProperty entries)
        {
            _scriptCounts.Clear();
            for (int i = 0; i < entries.arraySize; i++)
            {
                MonoScript script = GetScript(entries.GetArrayElementAtIndex(i));
                if (script != null)
                    _scriptCounts[script] = _scriptCounts.TryGetValue(script, out int count) ? count + 1 : 1;
            }
        }

        private static void AddDroppedScripts(SerializedProperty array, List<UnityEngine.Object> dropped)
        {
            HashSet<MonoScript> existing = new HashSet<MonoScript>();
            for (int i = 0; i < array.arraySize; i++)
            {
                MonoScript script = GetScript(array.GetArrayElementAtIndex(i));
                if (script != null)
                    existing.Add(script);
            }

            foreach (UnityEngine.Object item in dropped)
            {
                if (item is not MonoScript script || !existing.Add(script))
                    continue;

                array.InsertArrayElementAtIndex(array.arraySize);
                SerializedProperty element = array.GetArrayElementAtIndex(array.arraySize - 1);
                element.FindPropertyRelative("scriptableObjectScript").objectReferenceValue = script;
                element.FindPropertyRelative("icon").objectReferenceValue = null;
                element.FindPropertyRelative("includeDerivedTypes").boolValue = true;
            }
        }

        private static MonoScript GetScript(SerializedProperty element)
        {
            return element.FindPropertyRelative("scriptableObjectScript").objectReferenceValue as MonoScript;
        }

        private static bool IsScriptableObjectScript(MonoScript script)
        {
            Type type = script.GetClass();
            return type != null && typeof(ScriptableObject).IsAssignableFrom(type);
        }
    }
}
