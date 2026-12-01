using System;
using System.Collections.Generic;
using System.Linq;
using Entities.Enemies;
using UnityEditor;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;

namespace GridRoguelike.EditorTools
{
    // What picking an entry in the Add Node search does.
    internal sealed class BrainNodeChoice
    {
        public EnemyBrainNodeType NodeType;

        // A class to make a new asset from, or an existing asset to reuse. Both null for preplan and comment nodes.
        public Type NewAssetType;
        public ScriptableObject ExistingAsset;
    }

    // The searchable Add Node menu: new rules and conditions grouped like the Create menu, existing
    // rule and condition assets to reuse (this brain's folder first), and preplan and comment nodes.
    internal sealed class EnemyBrainNodeSearchProvider : ScriptableObject, ISearchWindowProvider
    {
        private EditorWindow _window;
        private EnemyBrainGraphView _graphView;
        private Texture2D _spacer;

        // A port to connect the new node to, when the menu was opened by dropping a connection in empty space.
        public Port PendingPort { get; set; }

        public void Init(EditorWindow window, EnemyBrainGraphView graphView)
        {
            _window = window;
            _graphView = graphView;

            // Entries without an icon sit further left than group entries; a blank icon lines them up.
            _spacer = new Texture2D(1, 1);
            _spacer.SetPixel(0, 0, Color.clear);
            _spacer.Apply();
            _spacer.hideFlags = HideFlags.HideAndDontSave;
        }

        private void OnDestroy()
        {
            if (_spacer != null)
                DestroyImmediate(_spacer);
        }

        public List<SearchTreeEntry> CreateSearchTree(SearchWindowContext context)
        {
            List<SearchTreeEntry> tree = new List<SearchTreeEntry>
            {
                new SearchTreeGroupEntry(new GUIContent("Add Node"), 0),
                new SearchTreeGroupEntry(new GUIContent("New Rule"), 1)
            };

            foreach (BrainNodeCategory category in new[]
                     {
                         BrainNodeCategory.Attack, BrainNodeCategory.Move, BrainNodeCategory.Utility, BrainNodeCategory.OtherRule
                     })
            {
                List<BrainNodeKind> kinds = EnemyBrainCatalog.Kinds.Where(kind => kind.Category == category).ToList();
                if (kinds.Count == 0)
                    continue;

                tree.Add(new SearchTreeGroupEntry(new GUIContent(EnemyBrainCatalog.CategoryLabel(category)), 2));
                foreach (BrainNodeKind kind in kinds)
                    tree.Add(Entry(kind.DisplayName, 3, NewAsset(EnemyBrainNodeType.Rule, kind.Type)));
            }

            tree.Add(new SearchTreeGroupEntry(new GUIContent("New Condition"), 1));
            foreach (BrainNodeKind kind in EnemyBrainCatalog.Kinds.Where(kind => kind.Category == BrainNodeCategory.Condition))
                tree.Add(Entry(kind.DisplayName, 2, NewAsset(EnemyBrainNodeType.Condition, kind.Type)));

            AddExistingAssets(tree, "Reuse Rule", conditions: false);
            AddExistingAssets(tree, "Reuse Condition", conditions: true);

            tree.Add(Entry("Preplan Option", 1, new BrainNodeChoice { NodeType = EnemyBrainNodeType.PrePlan }));
            tree.Add(Entry("Comment", 1, new BrainNodeChoice { NodeType = EnemyBrainNodeType.Comment }));
            return tree;
        }

        private void AddExistingAssets(List<SearchTreeEntry> tree, string groupName, bool conditions)
        {
            List<ScriptableObject> assets = EnemyBrainCatalog.FindNodeAssets(conditions);
            if (assets.Count == 0)
                return;

            string brainFolder = _graphView.BrainData != null ? EnemyBrainCatalog.FolderOf(_graphView.BrainData) : null;
            tree.Add(new SearchTreeGroupEntry(new GUIContent(groupName), 1));

            // This brain's folder first, then the rest grouped by folder.
            foreach (IGrouping<string, ScriptableObject> folder in assets
                         .GroupBy(EnemyBrainCatalog.FolderOf)
                         .OrderBy(group => group.Key == brainFolder ? 0 : 1)
                         .ThenBy(group => group.Key))
            {
                string folderName = folder.Key == brainFolder
                    ? "This Brain's Folder"
                    : folder.Key.Substring(folder.Key.LastIndexOf('/') + 1);
                tree.Add(new SearchTreeGroupEntry(new GUIContent(folderName), 2));

                foreach (ScriptableObject asset in folder)
                {
                    string label = asset.name + "  (" + EnemyBrainCatalog.DisplayNameOf(asset.GetType()) + ")";
                    tree.Add(Entry(label, 3, new BrainNodeChoice
                    {
                        NodeType = conditions ? EnemyBrainNodeType.Condition : EnemyBrainNodeType.Rule,
                        ExistingAsset = asset
                    }));
                }
            }
        }

        public bool OnSelectEntry(SearchTreeEntry entry, SearchWindowContext context)
        {
            if (entry.userData is not BrainNodeChoice choice || _window == null || _graphView == null)
                return false;

            // Screen position -> window -> graph content, so the node lands where the menu was opened.
            VisualElementPositions(context.screenMousePosition, out Vector2 graphPosition);
            _graphView.AddNode(choice, graphPosition, PendingPort);
            PendingPort = null;
            return true;
        }

        private void VisualElementPositions(Vector2 screenPosition, out Vector2 graphPosition)
        {
            Vector2 windowPosition = _window.rootVisualElement.ChangeCoordinatesTo(
                _window.rootVisualElement.parent, screenPosition - _window.position.position);
            graphPosition = _graphView.contentViewContainer.WorldToLocal(windowPosition);
        }

        private SearchTreeEntry Entry(string label, int level, BrainNodeChoice choice)
        {
            return new SearchTreeEntry(new GUIContent(label, _spacer)) { level = level, userData = choice };
        }

        private static BrainNodeChoice NewAsset(EnemyBrainNodeType nodeType, Type type)
        {
            return new BrainNodeChoice { NodeType = nodeType, NewAssetType = type };
        }
    }
}
