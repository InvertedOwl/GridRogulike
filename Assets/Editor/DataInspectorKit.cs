using System;
using System.Collections.Generic;
using System.Linq;
using Entities.Enemies;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace GridRoguelike.EditorTools
{
    // Shared look for the game's data asset inspectors: colors, styles, icons and thumbnails.
    internal static class DataInspectorKit
    {
        public const string DetailColor = "#8C8C8C";

        private static readonly Color NormalColor = new Color(0.35f, 0.58f, 0.80f);
        private static readonly Color HardColor = new Color(0.92f, 0.62f, 0.22f);
        private static readonly Color BossColor = new Color(0.86f, 0.32f, 0.32f);
        private static readonly Color EmptySlotColor = new Color(0.5f, 0.5f, 0.5f, 0.18f);

        private static GUIStyle _richLabel;
        private static GUIStyle _groupHeader;
        private static GUIStyle _hint;
        private static GUIStyle _dropZone;
        private static GUIStyle _wrappedTextArea;

        public static GUIStyle RichLabel => _richLabel ??= new GUIStyle(EditorStyles.label)
        {
            richText = true,
            clipping = TextClipping.Clip,
            alignment = TextAnchor.MiddleLeft
        };

        public static GUIStyle GroupHeader => _groupHeader ??= new GUIStyle(EditorStyles.boldLabel)
        {
            richText = true,
            fontSize = 13,
            alignment = TextAnchor.MiddleLeft
        };

        public static GUIStyle Hint => _hint ??= new GUIStyle(EditorStyles.miniLabel)
        {
            normal = { textColor = new Color(0.55f, 0.55f, 0.55f) },
            alignment = TextAnchor.MiddleLeft,
            clipping = TextClipping.Clip
        };

        public static GUIStyle DropZone => _dropZone ??= new GUIStyle(EditorStyles.helpBox)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Italic
        };

        public static GUIStyle WrappedTextArea => _wrappedTextArea ??= new GUIStyle(EditorStyles.textArea)
        {
            wordWrap = true
        };

        public static Color EnemyTypeColor(EnemyType type)
        {
            switch (type)
            {
                case EnemyType.Hard: return HardColor;
                case EnemyType.Boss: return BossColor;
                default: return NormalColor;
            }
        }

        public static string Gray(string text)
        {
            return "<color=" + DetailColor + ">" + text + "</color>";
        }

        public static GUIContent Icon(string iconName, string fallbackText, string tooltip)
        {
            // IconContent picks the dark-skin version of the icon when the editor is dark.
            Texture image = EditorGUIUtility.IconContent(iconName)?.image;
            return image != null ? new GUIContent(image, tooltip) : new GUIContent(fallbackText, tooltip);
        }

        public static GUIContent Warning(IEnumerable<string> problems)
        {
            return Icon("console.warnicon.sml", "!", string.Join("\n", problems));
        }

        // A single-line rect centered vertically in a taller row.
        public static Rect CenterLine(Rect rect)
        {
            float height = EditorGUIUtility.singleLineHeight;
            return new Rect(rect.x, rect.y + Mathf.Floor((rect.height - height) / 2f), rect.width, height);
        }

        public static void DrawGroupHeader(string title, Color color, string countText)
        {
            Rect rect = EditorGUILayout.GetControlRect(false, 22f);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y + 5f, 4f, 13f), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), new Color(0.5f, 0.5f, 0.5f, 0.35f));
            GUI.Label(new Rect(rect.x + 10f, rect.y, rect.width - 10f, rect.height),
                title + "  " + Gray(countText), GroupHeader);
        }

        public static void DrawSprite(Rect rect, Sprite sprite)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            if (sprite == null || sprite.texture == null)
            {
                EditorGUI.DrawRect(rect, EmptySlotColor);
                return;
            }

            Texture2D texture = sprite.texture;
            Rect source;
            try
            {
                source = sprite.textureRect;
            }
            catch (Exception)
            {
                // Tightly packed sprites have no rectangle; fall back to Unity's preview image.
                DrawTexture(rect, AssetPreview.GetAssetPreview(sprite) ?? AssetPreview.GetMiniThumbnail(sprite));
                return;
            }

            Rect uv = new Rect(source.x / texture.width, source.y / texture.height,
                source.width / texture.width, source.height / texture.height);
            GUI.DrawTextureWithTexCoords(Fit(rect, source.width / Mathf.Max(1f, source.height)), texture, uv, true);
        }

        public static void DrawTexture(Rect rect, Texture texture)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            if (texture == null)
            {
                EditorGUI.DrawRect(rect, EmptySlotColor);
                return;
            }

            GUI.DrawTexture(rect, texture, ScaleMode.ScaleToFit, true);
        }

        private static Rect Fit(Rect rect, float aspect)
        {
            float width = rect.width;
            float height = rect.height;
            if (aspect > width / height)
                height = width / aspect;
            else
                width = height * aspect;

            return new Rect(rect.x + (rect.width - width) / 2f, rect.y + (rect.height - height) / 2f, width, height);
        }

        public static string ReadString(SerializedProperty element, string field)
        {
            return element.FindPropertyRelative(field)?.stringValue ?? "";
        }

        // How many entries use each value of a string field, for spotting duplicate keys.
        public static Dictionary<string, int> CountValues(SerializedProperty array, string field)
        {
            Dictionary<string, int> counts = new Dictionary<string, int>();
            if (array == null)
                return counts;

            for (int i = 0; i < array.arraySize; i++)
            {
                string value = ReadString(array.GetArrayElementAtIndex(i), field);
                counts[value] = counts.TryGetValue(value, out int count) ? count + 1 : 1;
            }

            return counts;
        }
    }

    // A searchable list of entries for a data asset. Each entry is either a box with a one-line
    // summary that folds open to its fields (set DrawBody), or a compact row that holds its fields
    // directly (set Compact). Entries can be grouped, sorted, added, duplicated and deleted, and
    // anything GetProblems reports shows as a warning icon with the details in its tooltip.
    internal sealed class DataListView
    {
        private static readonly List<string> NoProblems = new List<string>();

        private readonly SerializedObject _serializedObject;
        private readonly string _arrayPath;
        private readonly string _searchStateKey;
        private readonly SearchField _searchField = new SearchField();

        public string ItemName = "entry";
        public string ItemNamePlural = "entries";

        public Func<SerializedProperty, IEnumerable<string>> GetSearchText;
        public Func<SerializedProperty, string> GetSortKey;

        public string[] GroupNames;
        public Func<SerializedProperty, int> GetGroup;
        public Func<int, Color> GetGroupColor;

        public bool Compact;
        public float RowHeight = EditorGUIUtility.singleLineHeight + 4f;
        public Action<Rect, SerializedProperty> DrawRow;
        public Action<SerializedProperty> DrawBody;
        public Func<SerializedProperty, List<string>> GetProblems;
        public Func<SerializedProperty, Color?> GetStripColor;

        public bool CanAdd = true;
        public bool CanDuplicate = true;
        public Func<SerializedProperty, bool> CanDeleteItem;
        public Action<SerializedProperty> ResetNewItem;

        public string DropHint;
        public Func<UnityEngine.Object, bool> AcceptsDrop;
        public Action<SerializedProperty, List<UnityEngine.Object>> OnDrop;

        public DataListView(SerializedObject serializedObject, string arrayPath)
        {
            _serializedObject = serializedObject;
            _arrayPath = arrayPath;
            _searchStateKey = "GridRoguelike.DataList." + serializedObject.targetObject.GetType().FullName + ".search";
        }

        // Kept in SessionState so the search survives selecting something else and coming back.
        private string Search
        {
            get => SessionState.GetString(_searchStateKey, "");
            set => SessionState.SetString(_searchStateKey, value ?? "");
        }

        private bool Foldable => !Compact && DrawBody != null;

        public void OnGUI()
        {
            SerializedProperty array = _serializedObject.FindProperty(_arrayPath);
            if (array == null)
            {
                EditorGUILayout.HelpBox("Couldn't find the \"" + _arrayPath + "\" list.", MessageType.Error);
                return;
            }

            DrawToolbar(array);
            if (OnDrop != null)
                DrawDropZone(array);
            EditorGUILayout.Space(4);

            if (array.arraySize == 0)
            {
                EditorGUILayout.HelpBox("No " + ItemNamePlural + " yet.", MessageType.Info);
                return;
            }

            List<int> shown = Enumerable.Range(0, array.arraySize)
                .Where(index => MatchesSearch(array.GetArrayElementAtIndex(index)))
                .ToList();

            if (shown.Count == 0)
            {
                EditorGUILayout.HelpBox("No " + ItemNamePlural + " match \"" + Search + "\".", MessageType.None);
                return;
            }

            if (GroupNames == null || GetGroup == null)
            {
                DrawItems(array, shown);
                return;
            }

            bool searching = !string.IsNullOrWhiteSpace(Search);
            for (int group = 0; group < GroupNames.Length; group++)
            {
                int groupIndex = group;
                List<int> inGroup = shown.Where(index => GetGroup(array.GetArrayElementAtIndex(index)) == groupIndex).ToList();
                int total = Enumerable.Range(0, array.arraySize)
                    .Count(index => GetGroup(array.GetArrayElementAtIndex(index)) == groupIndex);

                if (searching && inGroup.Count == 0)
                    continue;

                Color color = GetGroupColor?.Invoke(group) ?? Color.gray;
                DataInspectorKit.DrawGroupHeader(GroupNames[group], color,
                    searching ? inGroup.Count + " of " + total : total.ToString());

                if (inGroup.Count == 0)
                    EditorGUILayout.LabelField("None", DataInspectorKit.Hint);
                else
                    DrawItems(array, inGroup);

                EditorGUILayout.Space(6);
            }
        }

        // ---------- Toolbar ----------

        private void DrawToolbar(SerializedProperty array)
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            Search = _searchField.OnToolbarGUI(Search);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (Foldable)
            {
                if (GUILayout.Button("Expand all", EditorStyles.miniButtonLeft, GUILayout.ExpandWidth(false)))
                    SetVisibleExpanded(array, true);
                if (GUILayout.Button("Collapse all", EditorStyles.miniButtonRight, GUILayout.ExpandWidth(false)))
                    SetVisibleExpanded(array, false);
                GUILayout.Space(6f);
            }

            if (GetSortKey != null &&
                GUILayout.Button(new GUIContent("Sort A–Z", "Sort the " + ItemNamePlural + " by name."),
                    EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
            {
                Sort(array);
            }

            GUILayout.FlexibleSpace();
            GUILayout.Label(array.arraySize + " " + (array.arraySize == 1 ? ItemName : ItemNamePlural),
                EditorStyles.miniLabel);

            if (CanAdd)
            {
                GUILayout.Space(6f);
                if (GUILayout.Button("+ Add " + ItemName, EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    AddItem(array);
            }

            EditorGUILayout.EndHorizontal();
        }

        private void SetVisibleExpanded(SerializedProperty array, bool expanded)
        {
            for (int i = 0; i < array.arraySize; i++)
            {
                SerializedProperty element = array.GetArrayElementAtIndex(i);
                if (MatchesSearch(element))
                    element.isExpanded = expanded;
            }
        }

        private void Sort(SerializedProperty array)
        {
            int count = array.arraySize;
            List<int> sorted = Enumerable.Range(0, count)
                .OrderBy(index => GetGroup != null ? GetGroup(array.GetArrayElementAtIndex(index)) : 0)
                .ThenBy(index => GetSortKey(array.GetArrayElementAtIndex(index)) ?? "", StringComparer.OrdinalIgnoreCase)
                .ThenBy(index => index)
                .ToList();

            // current[position] is the original index of the entry now at that position.
            List<int> current = Enumerable.Range(0, count).ToList();
            for (int target = 0; target < count; target++)
            {
                int position = current.IndexOf(sorted[target]);
                if (position == target)
                    continue;

                array.MoveArrayElement(position, target);
                int moved = current[position];
                current.RemoveAt(position);
                current.Insert(target, moved);
            }

            FinishStructuralChange();
        }

        private void AddItem(SerializedProperty array)
        {
            int index = array.arraySize;
            array.InsertArrayElementAtIndex(index);

            // Inserting copies the last entry, so let the inspector reset it to a blank one.
            SerializedProperty element = array.GetArrayElementAtIndex(index);
            ResetNewItem?.Invoke(element);
            element.isExpanded = true;

            // Otherwise a search could hide the entry you just made.
            Search = "";
            FinishStructuralChange();
        }

        private void DrawDropZone(SerializedProperty array)
        {
            Rect rect = EditorGUILayout.GetControlRect(false, 26f);
            GUI.Box(rect, DropHint ?? "Drop assets here to add them", DataInspectorKit.DropZone);

            Event current = Event.current;
            if ((current.type != EventType.DragUpdated && current.type != EventType.DragPerform) ||
                !rect.Contains(current.mousePosition))
            {
                return;
            }

            List<UnityEngine.Object> accepted = DragAndDrop.objectReferences
                .Where(dropped => dropped != null && (AcceptsDrop == null || AcceptsDrop(dropped)))
                .ToList();
            if (accepted.Count == 0)
                return;

            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            current.Use();

            if (current.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                OnDrop(array, accepted);
                Search = "";
                FinishStructuralChange();
            }
        }

        // Applies an add, remove or reorder and restarts the GUI pass, since the rest of this pass
        // was laid out for the old list.
        private void FinishStructuralChange()
        {
            _serializedObject.ApplyModifiedProperties();
            GUIUtility.ExitGUI();
        }

        // ---------- Entries ----------

        private void DrawItems(SerializedProperty array, List<int> indices)
        {
            if (Compact)
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            for (int i = 0; i < indices.Count; i++)
                DrawItem(array, indices[i], i);

            if (Compact)
                EditorGUILayout.EndVertical();
        }

        private void DrawItem(SerializedProperty array, int index, int visibleIndex)
        {
            SerializedProperty element = array.GetArrayElementAtIndex(index);
            List<string> problems = GetProblems?.Invoke(element) ?? NoProblems;
            bool canDelete = CanDeleteItem?.Invoke(element) ?? true;

            if (!Compact)
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            Rect row = EditorGUILayout.GetControlRect(false, RowHeight);
            if (Compact && visibleIndex % 2 == 1)
                EditorGUI.DrawRect(new Rect(row.x - 3f, row.y - 1f, row.width + 6f, row.height + 2f), new Color(0f, 0f, 0f, 0.07f));

            // Compact rows always reserve the button and warning space so their columns line up.
            const float buttonWidth = 24f;
            float right = row.xMax;
            Rect deleteRect = default;
            Rect duplicateRect = default;
            Rect warningRect = default;
            if (canDelete || (Compact && CanDeleteItem != null))
            {
                right -= buttonWidth;
                deleteRect = DataInspectorKit.CenterLine(new Rect(right, row.y, buttonWidth, row.height));
            }

            if (CanDuplicate)
            {
                right -= buttonWidth + 2f;
                duplicateRect = DataInspectorKit.CenterLine(new Rect(right, row.y, buttonWidth, row.height));
            }

            if (problems.Count > 0 || Compact)
            {
                right -= 22f;
                warningRect = DataInspectorKit.CenterLine(new Rect(right, row.y, 20f, row.height));
            }

            float left = row.x + (Compact ? 2f : 6f);
            Rect content = new Rect(left, row.y, right - left - 4f, row.height);

            if (Foldable)
            {
                Rect arrowRect = DataInspectorKit.CenterLine(new Rect(content.x, row.y, 14f, row.height));
                Rect summaryRect = new Rect(content.x + 14f, row.y, content.width - 14f, row.height);

                // The whole summary toggles the entry, not just the arrow.
                Event current = Event.current;
                if (current.type == EventType.MouseDown && current.button == 0 && summaryRect.Contains(current.mousePosition))
                {
                    element.isExpanded = !element.isExpanded;
                    current.Use();
                }

                element.isExpanded = EditorGUI.Foldout(arrowRect, element.isExpanded, GUIContent.none, true);
                DrawRow?.Invoke(summaryRect, element);
            }
            else
            {
                DrawRow?.Invoke(content, element);
            }

            if (problems.Count > 0)
                GUI.Label(warningRect, DataInspectorKit.Warning(problems));

            if (CanDuplicate &&
                GUI.Button(duplicateRect, DataInspectorKit.Icon("TreeEditor.Duplicate", "⧉", "Duplicate this " + ItemName),
                    EditorStyles.miniButton))
            {
                array.InsertArrayElementAtIndex(index);
                array.GetArrayElementAtIndex(index + 1).isExpanded = true;
                FinishStructuralChange();
            }

            if (canDelete &&
                GUI.Button(deleteRect, DataInspectorKit.Icon("TreeEditor.Trash", "✕", "Delete this " + ItemName + " (Ctrl+Z to undo)"),
                    EditorStyles.miniButton))
            {
                array.DeleteArrayElementAtIndex(index);
                FinishStructuralChange();
            }

            if (Foldable && element.isExpanded)
            {
                EditorGUILayout.Space(2);
                DrawBody(element);
                EditorGUILayout.Space(2);
            }

            if (!Compact)
            {
                EditorGUILayout.EndVertical();

                Color? strip = GetStripColor?.Invoke(element);
                if (strip.HasValue)
                {
                    Rect box = GUILayoutUtility.GetLastRect();
                    EditorGUI.DrawRect(new Rect(box.x, box.y, 3f, box.height), strip.Value);
                }
            }
        }

        private bool MatchesSearch(SerializedProperty element)
        {
            string search = Search;
            if (string.IsNullOrWhiteSpace(search) || GetSearchText == null)
                return true;

            List<string> haystack = GetSearchText(element).Where(text => !string.IsNullOrEmpty(text)).ToList();
            string[] terms = search.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            return terms.All(term => haystack.Any(text => text.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0));
        }
    }
}
