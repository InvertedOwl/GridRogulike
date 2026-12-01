using System.Collections.Generic;
using System.Linq;
using ScriptableObjects;
using UnityEditor;
using UnityEngine;

namespace GridRoguelike.EditorTools
{
    // A grid of sprite tiles: each shows the sprite in a slot you can drop onto or click to pick,
    // with its key underneath. Drop sprites or textures on the drop zone to add them, keyed by name.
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
                Grid = true,
                CellSize = new Vector2(88f, 108f),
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

        // The tile below its warning/delete strip: a large sprite slot, then the key.
        private void DrawRow(Rect rect, SerializedProperty element)
        {
            const float slotSize = 64f;
            float lineHeight = EditorGUIUtility.singleLineHeight;

            // A sprite field this tall draws as a thumbnail slot: drop a sprite on it or click to pick one.
            Rect slot = new Rect(rect.x + (rect.width - slotSize) / 2f, rect.y + 1f, slotSize, slotSize);
            EditorGUI.ObjectField(slot, element.FindPropertyRelative("sprite"), typeof(Sprite), GUIContent.none);

            SerializedProperty key = element.FindPropertyRelative("key");
            Rect keyRect = new Rect(rect.x + 3f, rect.yMax - lineHeight - 3f, rect.width - 6f, lineHeight);
            EditorGUI.PropertyField(keyRect, key, new GUIContent("", key.stringValue));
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
