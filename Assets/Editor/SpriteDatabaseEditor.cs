using System.Collections.Generic;
using System.Linq;
using ScriptableObjects;
using UnityEditor;
using UnityEngine;

namespace GridRoguelike.EditorTools
{
    // A compact table of sprite keys with thumbnails. Drop sprites or textures on it to add them,
    // keyed by the sprite's name.
    [CustomEditor(typeof(SpriteDatabase))]
    public class SpriteDatabaseEditor : Editor
    {
        private const string MissingKey = "missing";

        private DataListView _view;
        private Dictionary<string, int> _keyCounts = new Dictionary<string, int>();

        private void OnEnable()
        {
            _view = new DataListView(serializedObject, "sprites")
            {
                ItemName = "sprite",
                ItemNamePlural = "sprites",
                Compact = true,
                RowHeight = 36f,
                CanDuplicate = false,
                GetSortKey = element => DataInspectorKit.ReadString(element, "key"),
                GetSearchText = element => new[]
                {
                    DataInspectorKit.ReadString(element, "key"),
                    element.FindPropertyRelative("sprite").objectReferenceValue?.name
                },
                DrawRow = DrawRow,
                GetProblems = GetProblems,
                ResetNewItem = element =>
                {
                    element.FindPropertyRelative("key").stringValue = "";
                    element.FindPropertyRelative("sprite").objectReferenceValue = null;
                },
                DropHint = "Drop sprites or textures here to add them (keyed by sprite name)",
                AcceptsDrop = dropped => dropped is Sprite || dropped is Texture2D,
                OnDrop = AddDroppedSprites
            };
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            _keyCounts = DataInspectorKit.CountValues(serializedObject.FindProperty("sprites"), "key");

            if (!_keyCounts.ContainsKey(MissingKey))
            {
                EditorGUILayout.HelpBox(
                    "There's no \"" + MissingKey + "\" entry. The game shows that sprite when a key isn't found, so unknown keys will show nothing.",
                    MessageType.Warning);
            }

            _view.OnGUI();
            serializedObject.ApplyModifiedProperties();
        }

        private void DrawRow(Rect rect, SerializedProperty element)
        {
            SerializedProperty sprite = element.FindPropertyRelative("sprite");
            DataInspectorKit.DrawSprite(new Rect(rect.x, rect.y + 2f, 32f, 32f), sprite.objectReferenceValue as Sprite);

            Rect line = DataInspectorKit.CenterLine(new Rect(rect.x + 40f, rect.y, rect.width - 40f, rect.height));
            float keyWidth = Mathf.Min(200f, line.width * 0.45f);
            EditorGUI.PropertyField(new Rect(line.x, line.y, keyWidth, line.height),
                element.FindPropertyRelative("key"), GUIContent.none);
            EditorGUI.ObjectField(new Rect(line.x + keyWidth + 6f, line.y, line.width - keyWidth - 6f, line.height),
                sprite, typeof(Sprite), GUIContent.none);
        }

        private List<string> GetProblems(SerializedProperty element)
        {
            List<string> problems = new List<string>();
            string key = DataInspectorKit.ReadString(element, "key");

            if (string.IsNullOrWhiteSpace(key))
                problems.Add("Has no key, so nothing can look it up.");
            else if (_keyCounts.TryGetValue(key, out int count) && count > 1)
                problems.Add("Another entry also uses the key \"" + key + "\". The game uses the last one.");

            if (element.FindPropertyRelative("sprite").objectReferenceValue == null)
                problems.Add("Has no sprite.");

            return problems;
        }

        private static void AddDroppedSprites(SerializedProperty array, List<Object> dropped)
        {
            HashSet<string> keys = new HashSet<string>();
            for (int i = 0; i < array.arraySize; i++)
                keys.Add(array.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue);

            List<string> skipped = new List<string>();
            foreach (Object item in dropped)
            {
                IEnumerable<Sprite> sprites = item is Sprite single
                    ? new[] { single }
                    : AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(item)).OfType<Sprite>();

                foreach (Sprite sprite in sprites)
                {
                    if (!keys.Add(sprite.name))
                    {
                        skipped.Add(sprite.name);
                        continue;
                    }

                    array.InsertArrayElementAtIndex(array.arraySize);
                    SerializedProperty element = array.GetArrayElementAtIndex(array.arraySize - 1);
                    element.FindPropertyRelative("key").stringValue = sprite.name;
                    element.FindPropertyRelative("sprite").objectReferenceValue = sprite;
                }
            }

            if (skipped.Count > 0)
                Debug.Log("Sprite database already has these keys, so they weren't added: " + string.Join(", ", skipped));
        }
    }
}
