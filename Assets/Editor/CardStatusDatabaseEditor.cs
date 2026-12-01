using System.Collections.Generic;
using System.Linq;
using Cards.CardStatuses;
using UnityEditor;
using UnityEngine;

namespace GridRoguelike.EditorTools
{
    // Card statuses are defined in code; this asset only sets each one's icon and color. The list
    // shows one row per status, flags entries the code doesn't know, and can add any the code has
    // that the asset is missing.
    [CustomEditor(typeof(CardStatusDatabase))]
    public class CardStatusDatabaseEditor : Editor
    {
        private DataListView _view;
        private HashSet<string> _statusKeys = new HashSet<string>();
        private Dictionary<string, int> _keyCounts = new Dictionary<string, int>();

        private void OnEnable()
        {
            _statusKeys = new HashSet<string>(CardStatusDatabase.StatusKeys);
            _view = new DataListView(serializedObject, "cardStatuses")
            {
                ItemName = "status",
                ItemNamePlural = "statuses",
                Compact = true,
                RowHeight = 36f,
                CanAdd = false,
                CanDuplicate = false,
                // Only entries the code doesn't define can be deleted; the game re-adds the rest.
                CanDeleteItem = element => !_statusKeys.Contains(DataInspectorKit.ReadString(element, "key")),
                GetSortKey = element => DataInspectorKit.ReadString(element, "key"),
                GetSearchText = element => new[] { DataInspectorKit.ReadString(element, "key") },
                DrawRow = DrawRow,
                GetProblems = GetProblems
            };
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            SerializedProperty statuses = serializedObject.FindProperty("cardStatuses");
            _keyCounts = DataInspectorKit.CountValues(statuses, "key");

            EditorGUILayout.HelpBox(
                "Statuses and what they do are defined in code (CardStatusDatabase.StatusLogic). This asset sets how each one looks.",
                MessageType.None);

            List<string> missing = _statusKeys.Where(key => !_keyCounts.ContainsKey(key)).OrderBy(key => key).ToList();
            if (missing.Count > 0)
            {
                EditorGUILayout.HelpBox("Defined in code but not set up here: " + string.Join(", ", missing) +
                                        ". They'll have no icon in game.", MessageType.Warning);
                if (GUILayout.Button("Add " + (missing.Count == 1 ? "it" : "them")))
                {
                    foreach (string key in missing)
                    {
                        statuses.InsertArrayElementAtIndex(statuses.arraySize);
                        SerializedProperty element = statuses.GetArrayElementAtIndex(statuses.arraySize - 1);
                        element.FindPropertyRelative("key").stringValue = key;
                        element.FindPropertyRelative("sprite").objectReferenceValue = null;
                        element.FindPropertyRelative("color").colorValue = Color.white;
                    }

                    serializedObject.ApplyModifiedProperties();
                    GUIUtility.ExitGUI();
                }
            }

            _view.OnGUI();
            serializedObject.ApplyModifiedProperties();
        }

        private void DrawRow(Rect rect, SerializedProperty element)
        {
            SerializedProperty sprite = element.FindPropertyRelative("sprite");
            DataInspectorKit.DrawSprite(new Rect(rect.x, rect.y + 2f, 32f, 32f), sprite.objectReferenceValue as Sprite);

            Rect line = DataInspectorKit.CenterLine(new Rect(rect.x + 40f, rect.y, rect.width - 40f, rect.height));
            const float keyWidth = 110f;
            const float colorWidth = 64f;

            GUI.Label(new Rect(line.x, line.y, keyWidth, line.height),
                "<b>" + DataInspectorKit.ReadString(element, "key") + "</b>", DataInspectorKit.RichLabel);
            EditorGUI.ObjectField(new Rect(line.x + keyWidth, line.y, line.width - keyWidth - colorWidth - 6f, line.height),
                sprite, typeof(Sprite), GUIContent.none);
            EditorGUI.PropertyField(new Rect(line.xMax - colorWidth, line.y, colorWidth, line.height),
                element.FindPropertyRelative("color"), GUIContent.none);
        }

        private List<string> GetProblems(SerializedProperty element)
        {
            List<string> problems = new List<string>();
            string key = DataInspectorKit.ReadString(element, "key");

            if (!_statusKeys.Contains(key))
                problems.Add("\"" + key + "\" isn't a status in code, so the game drops this entry.");
            else if (_keyCounts.TryGetValue(key, out int count) && count > 1)
                problems.Add("\"" + key + "\" is listed more than once. The game errors when it loads statuses.");

            if (element.FindPropertyRelative("sprite").objectReferenceValue == null)
                problems.Add("Has no icon.");

            return problems;
        }
    }
}
