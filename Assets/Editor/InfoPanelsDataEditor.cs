using System.Collections.Generic;
using ScriptableObjects;
using UnityEditor;
using UnityEngine;

namespace GridRoguelike.EditorTools
{
    // Info panels fold down to icon, title, key and description, with a preview of the panel as the
    // game draws it. Warns about keys that are blank, repeated, or hidden inside another key.
    [CustomEditor(typeof(InfoPanelsData))]
    public class InfoPanelsDataEditor : Editor
    {
        private static readonly Color PreviewBackground = new Color(0.13f, 0.13f, 0.15f);

        private DataListView _view;
        private Dictionary<string, int> _keyCounts = new Dictionary<string, int>();
        private readonly List<string> _keys = new List<string>();
        private GUIStyle _previewTitleStyle;
        private GUIStyle _previewDescriptionStyle;

        private void OnEnable()
        {
            _view = new DataListView(serializedObject, "infoPanels")
            {
                ItemName = "panel",
                ItemNamePlural = "panels",
                GetSortKey = element => DataInspectorKit.ReadString(element, "key"),
                GetSearchText = element => new[]
                {
                    DataInspectorKit.ReadString(element, "key"),
                    DataInspectorKit.ReadString(element, "title"),
                    DataInspectorKit.ReadString(element, "description")
                },
                GetStripColor = element => Opaque(element.FindPropertyRelative("color").colorValue),
                DrawRow = DrawSummary,
                DrawBody = DrawBody,
                GetProblems = GetProblems,
                ResetNewItem = element =>
                {
                    element.FindPropertyRelative("key").stringValue = "";
                    element.FindPropertyRelative("sprite").objectReferenceValue = null;
                    element.FindPropertyRelative("color").colorValue = Color.white;
                    element.FindPropertyRelative("title").stringValue = "";
                    element.FindPropertyRelative("description").stringValue = "";
                }
            };
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            SerializedProperty panels = serializedObject.FindProperty("infoPanels");
            _keyCounts = DataInspectorKit.CountValues(panels, "key");
            _keys.Clear();
            _keys.AddRange(_keyCounts.Keys);

            EditorGUILayout.HelpBox(
                "A panel shows when a card's text contains its key (any capitalization). Panels with the same title only show once.",
                MessageType.None);
            _view.OnGUI();
            serializedObject.ApplyModifiedProperties();
        }

        private void DrawSummary(Rect rect, SerializedProperty element)
        {
            Sprite sprite = element.FindPropertyRelative("sprite").objectReferenceValue as Sprite;
            DataInspectorKit.DrawSprite(new Rect(rect.x, rect.y + (rect.height - 18f) / 2f, 18f, 18f), sprite);

            string title = DataInspectorKit.ReadString(element, "title");
            string key = DataInspectorKit.ReadString(element, "key");
            string description = DataInspectorKit.ReadString(element, "description");

            string label = "<b>" + (string.IsNullOrEmpty(title) ? "<i>Untitled</i>" : title) + "</b>   " +
                           DataInspectorKit.Gray((string.IsNullOrEmpty(key) ? "no key" : key) +
                                                 (string.IsNullOrEmpty(description) ? "" : "  ·  " + description));
            GUI.Label(new Rect(rect.x + 24f, rect.y, rect.width - 24f, rect.height), label, DataInspectorKit.RichLabel);
        }

        private void DrawBody(SerializedProperty element)
        {
            EditorGUILayout.PropertyField(element.FindPropertyRelative("key"),
                new GUIContent("Key", "Shows this panel when a card's text contains this word (any capitalization)."));
            EditorGUILayout.PropertyField(element.FindPropertyRelative("title"), new GUIContent("Title"));
            EditorGUILayout.PropertyField(element.FindPropertyRelative("sprite"), new GUIContent("Icon"));
            EditorGUILayout.PropertyField(element.FindPropertyRelative("color"),
                new GUIContent("Color", "The title is drawn in this color."));

            SerializedProperty description = element.FindPropertyRelative("description");
            EditorGUILayout.LabelField("Description");
            EditorGUI.BeginChangeCheck();
            string text = EditorGUILayout.TextArea(description.stringValue, DataInspectorKit.WrappedTextArea,
                GUILayout.MinHeight(EditorGUIUtility.singleLineHeight * 3f));
            if (EditorGUI.EndChangeCheck())
                description.stringValue = text;

            EditorGUILayout.Space(4);
            DrawPreview(element);
        }

        // Roughly how the panel looks in game: icon, title in the panel's color, then the description.
        private void DrawPreview(SerializedProperty element)
        {
            if (_previewTitleStyle == null)
            {
                _previewTitleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 13, alignment = TextAnchor.MiddleLeft };
                _previewDescriptionStyle = new GUIStyle(EditorStyles.label)
                {
                    wordWrap = true,
                    normal = { textColor = new Color(0.88f, 0.88f, 0.88f) }
                };
            }

            const float padding = 8f;
            const float iconSize = 28f;
            string description = DataInspectorKit.ReadString(element, "description");

            // The height has to be known before layout gives us a rect, so estimate the width from
            // the inspector's width minus its margins and the entry box.
            float estimatedWidth = Mathf.Max(80f, EditorGUIUtility.currentViewWidth - 64f);
            float descriptionHeight = _previewDescriptionStyle.CalcHeight(new GUIContent(description), estimatedWidth - padding * 2f);
            Rect rect = EditorGUILayout.GetControlRect(false, padding * 2f + iconSize + 4f + descriptionHeight);

            EditorGUI.DrawRect(rect, PreviewBackground);
            DataInspectorKit.DrawSprite(new Rect(rect.x + padding, rect.y + padding, iconSize, iconSize),
                element.FindPropertyRelative("sprite").objectReferenceValue as Sprite);

            _previewTitleStyle.normal.textColor = Opaque(element.FindPropertyRelative("color").colorValue);
            GUI.Label(new Rect(rect.x + padding + iconSize + 8f, rect.y + padding, rect.width - iconSize - padding * 3f, iconSize),
                DataInspectorKit.ReadString(element, "title"), _previewTitleStyle);

            GUI.Label(new Rect(rect.x + padding, rect.y + padding + iconSize + 4f, rect.width - padding * 2f, descriptionHeight),
                description, _previewDescriptionStyle);
        }

        private List<string> GetProblems(SerializedProperty element)
        {
            List<string> problems = new List<string>();
            string key = DataInspectorKit.ReadString(element, "key");

            if (string.IsNullOrWhiteSpace(key))
            {
                problems.Add("Has no key, so it never shows.");
            }
            else
            {
                if (_keyCounts.TryGetValue(key, out int count) && count > 1)
                    problems.Add("Another panel also uses the key \"" + key + "\".");

                foreach (string other in _keys)
                {
                    if (!string.IsNullOrEmpty(other) && other != key &&
                        other.IndexOf(key, System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        problems.Add("Also shows for text containing \"" + other + "\", since that has \"" + key + "\" in it.");
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(DataInspectorKit.ReadString(element, "title")))
                problems.Add("Has no title.");

            if (element.FindPropertyRelative("sprite").objectReferenceValue == null)
                problems.Add("Has no icon.");

            return problems;
        }

        private static Color Opaque(Color color)
        {
            color.a = 1f;
            return color;
        }
    }
}
