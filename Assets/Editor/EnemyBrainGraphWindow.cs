using System;
using System.Collections.Generic;
using System.Linq;
using Entities.Enemies;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.Experimental.GraphView;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace GridRoguelike.EditorTools
{
    // The enemy brain editor: a list of every brain (and the enemies that run it) on the left, the
    // brain's graph in the middle, and a list of problems along the bottom. Double-clicking a brain
    // asset opens it here.
    public class EnemyBrainGraphWindow : EditorWindow
    {
        private static readonly Color SelectedRowColor = new Color(0.25f, 0.45f, 0.8f, 0.45f);
        private static readonly Color HoverRowColor = new Color(1f, 1f, 1f, 0.06f);
        private static readonly Color MutedTextColor = new Color(0.62f, 0.62f, 0.62f);
        private const float BrainListWidth = 230f;

        // Serialized so the window comes back the same after a script reload.
        [SerializeField] private EnemyBrainData currentBrain;
        [SerializeField] private bool showBrainList = true;
        [SerializeField] private bool showProblems = true;
        [SerializeField] private bool showMiniMap;
        [SerializeField] private string brainSearch = "";

        private EnemyBrainGraphView graphView;
        private ObjectField brainDataField;
        private VisualElement brainListPanel;
        private ScrollView brainListScroll;
        private VisualElement problemsPanel;
        private ScrollView problemsScroll;
        private ToolbarToggle problemsToggle;
        private Label emptyStateLabel;

        private List<EnemyBrainData> brains = new List<EnemyBrainData>();
        private Dictionary<EnemyBrainData, List<BrainUser>> brainUsers = new Dictionary<EnemyBrainData, List<BrainUser>>();
        private List<ScriptableObjects.EnemiesData> enemyDatabases = new List<ScriptableObjects.EnemiesData>();
        private int lastEnemiesDirtyCount = -1;
        [NonSerialized] private string lastListedSignature;

        // Portraits of the enemies running each brain, rendered once per character.
        private const float PortraitSize = 34f;
        private const float PortraitGap = 4f;
        private EnemyThumbnails thumbnails;
        [NonSerialized] private GUIStyle portraitInitialsStyle;

        [MenuItem("Tools/Enemy Brain Graph")]
        public static void Open()
        {
            EnemyBrainGraphWindow window = GetWindow<EnemyBrainGraphWindow>();
            window.titleContent = new GUIContent("Enemy Brain Graph");
        }

        public static void OpenBrain(EnemyBrainData brain)
        {
            EnemyBrainGraphWindow window = GetWindow<EnemyBrainGraphWindow>();
            window.titleContent = new GUIContent("Enemy Brain Graph");
            window.SetBrain(brain);
            window.Focus();
        }

        // Double-clicking a brain asset opens it in this window.
        [OnOpenAsset]
        public static bool OnOpenAsset(int instanceId, int line)
        {
            // Unity 6.3 marks the int lookup obsolete in favor of EntityId, but this callback still
            // passes an int, and the lookup still works.
#pragma warning disable CS0618
            UnityEngine.Object opened = EditorUtility.InstanceIDToObject(instanceId);
#pragma warning restore CS0618
            if (opened is not EnemyBrainData brain)
                return false;

            OpenBrain(brain);
            return true;
        }

        private void OnEnable()
        {
            rootVisualElement.Clear();
            rootVisualElement.style.flexDirection = FlexDirection.Column;

            CreateToolbar();

            VisualElement body = new VisualElement();
            body.style.flexGrow = 1f;
            body.style.flexDirection = FlexDirection.Row;
            rootVisualElement.Add(body);

            thumbnails = new EnemyThumbnails(96);
            body.Add(CreateBrainList());
            body.Add(CreateGraphColumn());

            RefreshBrainList();

            EnemyBrainData startBrain = Selection.activeObject as EnemyBrainData ?? currentBrain;
            SetBrain(startBrain);

            // OnEnable also runs in the middle of a script reload, where reading the enemies database
            // can come back without its enemies' brains; read it again once the editor has settled.
            EditorApplication.delayCall += RefreshBrainList;
            EditorApplication.projectChanged += RefreshBrainList;
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private void OnDisable()
        {
            EditorApplication.delayCall -= RefreshBrainList;
            EditorApplication.projectChanged -= RefreshBrainList;
            Undo.undoRedoPerformed -= OnUndoRedo;

            graphView?.Dispose();
            rootVisualElement.Clear();
            graphView = null;
            brainDataField = null;
            brainListScroll = null;

            thumbnails?.Dispose();
            thumbnails = null;
        }

        // Picks up enemies, brains and brain assignments changed while the window was in the background.
        private void OnFocus()
        {
            RefreshBrainList();
        }

        // Keeps "Used by" current while you change which brain an enemy runs in the enemies inspector,
        // which edits the database without saving it, so projectChanged never hears about it.
        private void OnInspectorUpdate()
        {
            if (EnemiesDirtyCount() != lastEnemiesDirtyCount)
                ReadBrainUsers();
        }

        private int EnemiesDirtyCount()
        {
            return enemyDatabases.Where(database => database != null).Sum(database => EditorUtility.GetDirtyCount(database));
        }

        private void OnSelectionChange()
        {
            if (Selection.activeObject is EnemyBrainData brainData && brainData != currentBrain)
                SetBrain(brainData);
        }

        private void OnUndoRedo()
        {
            graphView?.Reload();
            RebuildBrainRows();
        }

        private void SetBrain(EnemyBrainData brain)
        {
            currentBrain = brain;
            brainDataField?.SetValueWithoutNotify(brain);
            graphView?.SetBrainData(brain);

            if (emptyStateLabel != null)
                emptyStateLabel.style.display = brain == null ? DisplayStyle.Flex : DisplayStyle.None;

            RebuildBrainRows();
        }

        // ---------- Toolbar ----------

        private void CreateToolbar()
        {
            Toolbar toolbar = new Toolbar();

            ToolbarToggle listToggle = new ToolbarToggle { text = "Brains", value = showBrainList, tooltip = "Show or hide the list of brains." };
            listToggle.RegisterValueChangedCallback(evt =>
            {
                showBrainList = evt.newValue;
                if (brainListPanel != null)
                    brainListPanel.style.display = showBrainList ? DisplayStyle.Flex : DisplayStyle.None;
            });
            toolbar.Add(listToggle);

            brainDataField = new ObjectField
            {
                objectType = typeof(EnemyBrainData),
                allowSceneObjects = false,
                tooltip = "The brain being edited. Drop a brain asset here or pick one from the list."
            };
            brainDataField.style.width = 200f;
            brainDataField.RegisterValueChangedCallback(evt => SetBrain(evt.newValue as EnemyBrainData));
            toolbar.Add(brainDataField);

            toolbar.Add(new ToolbarButton(() => graphView?.OpenNodeSearchAtCenter())
            {
                text = "Add Node",
                tooltip = "Add a rule, condition, preplan option or comment (Space over the graph)."
            });
            toolbar.Add(new ToolbarButton(() => graphView?.FrameAll())
            {
                text = "Frame All",
                tooltip = "Fit the whole brain in view (A)."
            });

            ToolbarToggle miniMapToggle = new ToolbarToggle { text = "Minimap", value = showMiniMap };
            miniMapToggle.RegisterValueChangedCallback(evt =>
            {
                showMiniMap = evt.newValue;
                graphView?.SetMiniMapVisible(showMiniMap);
            });
            toolbar.Add(miniMapToggle);

            problemsToggle = new ToolbarToggle { text = "Problems", value = showProblems, tooltip = "Show or hide the problems list." };
            problemsToggle.RegisterValueChangedCallback(evt =>
            {
                showProblems = evt.newValue;
                if (problemsPanel != null)
                    problemsPanel.style.display = showProblems ? DisplayStyle.Flex : DisplayStyle.None;
            });
            toolbar.Add(problemsToggle);

            ToolbarSpacer spacer = new ToolbarSpacer();
            spacer.style.flexGrow = 1f;
            toolbar.Add(spacer);

            toolbar.Add(new ToolbarButton(() =>
            {
                if (currentBrain == null)
                    return;
                Selection.activeObject = currentBrain;
                EditorGUIUtility.PingObject(currentBrain);
            })
            {
                text = "Select Asset",
                tooltip = "Select this brain in the Project window."
            });

            toolbar.Add(new ToolbarButton(() =>
            {
                if (graphView?.BrainData == null)
                    return;
                EditorUtility.SetDirty(graphView.BrainData);
                AssetDatabase.SaveAssets();
            })
            {
                text = "Save"
            });

            rootVisualElement.Add(toolbar);
        }

        // ---------- Brain list ----------

        private VisualElement CreateBrainList()
        {
            brainListPanel = new VisualElement();
            brainListPanel.style.width = BrainListWidth;
            brainListPanel.style.flexShrink = 0f;
            brainListPanel.style.borderRightWidth = 1f;
            brainListPanel.style.borderRightColor = new Color(0f, 0f, 0f, 0.4f);
            brainListPanel.style.display = showBrainList ? DisplayStyle.Flex : DisplayStyle.None;

            ToolbarSearchField search = new ToolbarSearchField { value = brainSearch };
            search.style.width = StyleKeyword.Auto;
            search.style.flexGrow = 1f;
            search.RegisterValueChangedCallback(evt =>
            {
                brainSearch = evt.newValue;
                RebuildBrainRows();
            });

            Toolbar searchBar = new Toolbar();
            searchBar.Add(search);
            brainListPanel.Add(searchBar);

            brainListScroll = new ScrollView();
            brainListScroll.style.flexGrow = 1f;
            brainListPanel.Add(brainListScroll);

            VisualElement buttons = new VisualElement();
            buttons.style.flexDirection = FlexDirection.Row;
            buttons.style.paddingLeft = 4f;
            buttons.style.paddingRight = 4f;
            buttons.style.paddingTop = 4f;
            buttons.style.paddingBottom = 4f;

            Button newButton = new Button(CreateNewBrain) { text = "+ New Brain", tooltip = "Make a new brain asset." };
            newButton.style.flexGrow = 1f;
            buttons.Add(newButton);

            Button duplicateButton = new Button(DuplicateBrain)
            {
                text = "Duplicate",
                tooltip = "Copy this brain. The copy shares its rule and condition assets; use Make Unique Copy on a node to give it its own."
            };
            duplicateButton.style.flexGrow = 1f;
            buttons.Add(duplicateButton);

            brainListPanel.Add(buttons);
            return brainListPanel;
        }

        private void RefreshBrainList()
        {
            brains = EnemyBrainCatalog.FindBrains();
            enemyDatabases = EnemyBrainCatalog.FindEnemyDatabases();
            ReadBrainUsers();
        }

        // Rebuilds the rows only when what they show changed, since this runs on focus and a rebuild
        // under a click would swallow it.
        private void ReadBrainUsers()
        {
            brainUsers = EnemyBrainCatalog.FindBrainUsers(enemyDatabases);
            lastEnemiesDirtyCount = EnemiesDirtyCount();

            string listed = ListedSignature();
            if (listed == lastListedSignature && brainListScroll != null && brainListScroll.childCount > 0)
                return;

            lastListedSignature = listed;
            RebuildBrainRows();
        }

        // Every brain with the names and looks of the enemies running it.
        private string ListedSignature()
        {
            return string.Join("\n", brains.Where(brain => brain != null).Select(brain =>
            {
                List<BrainUser> users = brainUsers.TryGetValue(brain, out List<BrainUser> found) ? found : new List<BrainUser>();
                return brain.name + "#" + (brain.nodes?.Count ?? 0) + ":" +
                       string.Join(",", users.Select(user => user.Name + "/" + LookName(user)));
            }));
        }

        private static string LookName(BrainUser user)
        {
            if (user.Entry.skeleton != null)
                return user.Entry.skeleton.name;
            return user.Entry.sprite != null ? user.Entry.sprite.name : "";
        }

        private void RebuildBrainRows()
        {
            if (brainListScroll == null)
                return;

            brainListScroll.Clear();
            string[] terms = (brainSearch ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            int shown = 0;

            foreach (EnemyBrainData brain in brains)
            {
                if (brain == null)
                    continue;

                List<BrainUser> users = brainUsers.TryGetValue(brain, out List<BrainUser> found) ? found : new List<BrainUser>();
                List<string> haystack = users.Select(user => user.Name).Append(brain.name).ToList();
                if (!terms.All(term => haystack.Any(text => text.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)))
                    continue;

                brainListScroll.Add(CreateBrainRow(brain, users));
                shown++;
            }

            if (shown == 0)
            {
                brainListScroll.Add(MutedLabel(brains.Count == 0
                    ? "No brains yet. Press + New Brain to make one."
                    : "No brains match the search."));
            }
        }

        private VisualElement CreateBrainRow(EnemyBrainData brain, List<BrainUser> users)
        {
            bool selected = brain == currentBrain;
            int rules = brain.nodes?.Count(node => node != null && node.type == EnemyBrainNodeType.Rule) ?? 0;
            int conditions = brain.nodes?.Count(node => node != null && node.type == EnemyBrainNodeType.Condition) ?? 0;

            VisualElement row = new VisualElement();
            row.style.paddingLeft = 8f;
            row.style.paddingRight = 6f;
            row.style.paddingTop = 4f;
            row.style.paddingBottom = 5f;
            row.style.borderBottomWidth = 1f;
            row.style.borderBottomColor = new Color(0f, 0f, 0f, 0.2f);
            row.style.backgroundColor = selected ? SelectedRowColor : Color.clear;
            row.tooltip = AssetDatabase.GetAssetPath(brain);

            Label name = new Label(brain.name);
            name.style.unityFontStyleAndWeight = FontStyle.Bold;
            row.Add(name);
            if (users.Count > 0)
                row.Add(CreatePortraitStrip(users));
            row.Add(MutedLabel(users.Count > 0
                ? "Used by " + string.Join(", ", users.Select(user => user.Name))
                : "Not used by any enemy"));
            row.Add(MutedLabel(Plural(rules, "rule") + " · " + Plural(conditions, "condition")));

            row.RegisterCallback<MouseEnterEvent>(_ =>
            {
                if (brain != currentBrain)
                    row.style.backgroundColor = HoverRowColor;
            });
            row.RegisterCallback<MouseLeaveEvent>(_ =>
                row.style.backgroundColor = brain == currentBrain ? SelectedRowColor : Color.clear);
            row.RegisterCallback<ClickEvent>(_ => SetBrain(brain));
            return row;
        }

        // The enemies running a brain, drawn as the game draws them, wrapping to the list's width.
        // Drawn with IMGUI so the pictures render the same way they do in the enemies inspector.
        private VisualElement CreatePortraitStrip(List<BrainUser> users)
        {
            // The list's width minus the row's padding and the scrollbar.
            float available = BrainListWidth - 14f - 14f;
            int perLine = Mathf.Max(1, Mathf.FloorToInt((available + PortraitGap) / (PortraitSize + PortraitGap)));
            int lines = Mathf.CeilToInt(users.Count / (float)perLine);

            IMGUIContainer strip = new IMGUIContainer(() =>
            {
                for (int i = 0; i < users.Count; i++)
                {
                    Rect rect = new Rect((i % perLine) * (PortraitSize + PortraitGap), (i / perLine) * (PortraitSize + PortraitGap),
                        PortraitSize, PortraitSize);
                    DrawPortrait(rect, users[i]);
                }
            });
            strip.style.height = lines * (PortraitSize + PortraitGap) - PortraitGap;
            strip.style.marginTop = 3f;
            strip.style.marginBottom = 2f;
            return strip;
        }

        // The character if it has a look, else its initials. Hover for its name and health.
        private void DrawPortrait(Rect rect, BrainUser user)
        {
            Texture2D thumbnail = null;
            if (Event.current.type == EventType.Repaint)
            {
                thumbnail = thumbnails?.Get(user.Prefab, user.Entry);
                if (thumbnail != null)
                    GUI.DrawTexture(rect, thumbnail, ScaleMode.ScaleToFit);
                else
                    EditorGUI.DrawRect(rect, new Color(0f, 0f, 0f, 0.3f));
            }

            portraitInitialsStyle ??= new GUIStyle(EditorStyles.miniBoldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };

            string initials = thumbnail == null && Event.current.type == EventType.Repaint ? Initials(user.Name) : "";
            GUI.Label(rect, new GUIContent(initials, user.Name + " · " + user.Entry.maxHealth + " HP"), portraitInitialsStyle);
        }

        private static string Initials(string name)
        {
            if (string.IsNullOrEmpty(name))
                return "?";
            return name.Length > 1 ? name.Substring(0, 1).ToUpperInvariant() + name.Substring(1, 1) : name.ToUpperInvariant();
        }

        private void CreateNewBrain()
        {
            string folder = currentBrain != null ? EnemyBrainCatalog.FolderOf(currentBrain) : "Assets";
            string path = EditorUtility.SaveFilePanelInProject("New Enemy Brain", "NewBrain", "asset",
                "Choose where to save the new brain.", folder);
            if (string.IsNullOrEmpty(path))
                return;

            EnemyBrainData brain = CreateInstance<EnemyBrainData>();
            brain.EnsurePlanNodes();
            AssetDatabase.CreateAsset(brain, path);
            AssetDatabase.SaveAssets();

            RefreshBrainList();
            SetBrain(brain);
        }

        private void DuplicateBrain()
        {
            if (currentBrain == null)
                return;

            string source = AssetDatabase.GetAssetPath(currentBrain);
            string target = AssetDatabase.GenerateUniqueAssetPath(source);
            if (!AssetDatabase.CopyAsset(source, target))
                return;

            RefreshBrainList();
            SetBrain(AssetDatabase.LoadAssetAtPath<EnemyBrainData>(target));
        }

        // ---------- Graph and problems ----------

        private VisualElement CreateGraphColumn()
        {
            VisualElement column = new VisualElement();
            column.style.flexGrow = 1f;
            column.style.flexDirection = FlexDirection.Column;

            VisualElement graphHost = new VisualElement();
            graphHost.style.flexGrow = 1f;
            column.Add(graphHost);

            graphView = new EnemyBrainGraphView(this);
            graphView.StretchToParentSize();
            graphView.SetMiniMapVisible(showMiniMap);
            graphView.ProblemsChanged += RebuildProblems;
            graphHost.Add(graphView);

            emptyStateLabel = new Label("Pick a brain on the left, or press + New Brain.");
            emptyStateLabel.style.position = Position.Absolute;
            emptyStateLabel.style.left = 0f;
            emptyStateLabel.style.right = 0f;
            emptyStateLabel.style.top = 0f;
            emptyStateLabel.style.bottom = 0f;
            emptyStateLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            emptyStateLabel.style.color = MutedTextColor;
            emptyStateLabel.style.fontSize = 14f;
            emptyStateLabel.pickingMode = PickingMode.Ignore;
            graphHost.Add(emptyStateLabel);

            Label hints = new Label("Space: add node · drag a connection into empty space to add a connected node · " +
                                    "A: frame all · F: frame selection · Ctrl+D: duplicate");
            hints.style.position = Position.Absolute;
            hints.style.right = 8f;
            hints.style.bottom = 4f;
            hints.style.fontSize = 10f;
            hints.style.color = MutedTextColor;
            hints.pickingMode = PickingMode.Ignore;
            graphHost.Add(hints);

            problemsPanel = new VisualElement();
            problemsPanel.style.maxHeight = 140f;
            problemsPanel.style.borderTopWidth = 1f;
            problemsPanel.style.borderTopColor = new Color(0f, 0f, 0f, 0.5f);
            problemsPanel.style.display = showProblems ? DisplayStyle.Flex : DisplayStyle.None;

            problemsScroll = new ScrollView();
            problemsScroll.style.paddingTop = 2f;
            problemsScroll.style.paddingBottom = 2f;
            problemsPanel.Add(problemsScroll);
            column.Add(problemsPanel);

            return column;
        }

        private void RebuildProblems()
        {
            if (problemsScroll == null || graphView == null)
                return;

            List<BrainProblem> problems = graphView.Problems;
            problemsToggle.text = problems.Count == 0 ? "Problems" : "Problems (" + problems.Count + ")";
            problemsScroll.Clear();

            if (graphView.BrainData == null)
                return;

            if (problems.Count == 0)
            {
                Label clear = MutedLabel("No problems found.");
                clear.style.paddingLeft = 8f;
                problemsScroll.Add(clear);
                return;
            }

            foreach (BrainProblem problem in problems)
            {
                VisualElement row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.paddingLeft = 6f;
                row.style.paddingTop = 2f;
                row.style.paddingBottom = 2f;
                row.tooltip = "Click to show this node.";

                Image icon = new Image
                {
                    image = EditorGUIUtility.IconContent(problem.IsError ? "console.erroricon.sml" : "console.warnicon.sml").image
                };
                icon.style.width = 16f;
                icon.style.height = 16f;
                icon.style.marginRight = 6f;
                row.Add(icon);
                row.Add(new Label(problem.Message));

                row.RegisterCallback<MouseEnterEvent>(_ => row.style.backgroundColor = HoverRowColor);
                row.RegisterCallback<MouseLeaveEvent>(_ => row.style.backgroundColor = Color.clear);
                string guid = problem.NodeGuid;
                row.RegisterCallback<ClickEvent>(_ => graphView.FocusNode(guid));
                problemsScroll.Add(row);
            }
        }

        private static Label MutedLabel(string text)
        {
            Label label = new Label(text);
            label.style.fontSize = 10f;
            label.style.color = MutedTextColor;
            label.style.whiteSpace = WhiteSpace.Normal;
            return label;
        }

        private static string Plural(int count, string word)
        {
            return count + " " + word + (count == 1 ? "" : "s");
        }
    }

    // Something wrong with a brain, tied to the node it's about.
    public sealed class BrainProblem
    {
        public string Message;
        public string NodeGuid;
        public bool IsError;
    }

    public class EnemyBrainGraphView : GraphView
    {
        internal const float GridSpacing = 15f;
        private const string GraphStylePath = "Assets/Editor/EnemyBrainGraph.uss";
        private const string ClipboardPrefix = "EnemyBrainNodes:";

        private readonly Dictionary<string, EnemyBrainGraphNode> nodeViews = new();
        private readonly EditorWindow window;
        private readonly EnemyBrainNodeSearchProvider searchProvider;
        private readonly MiniMap miniMap;
        private List<EnemyBrainData> allBrains = new List<EnemyBrainData>();
        private Vector2 lastMouseWorldPosition;
        private bool isLoading;
        private bool problemsQueued;

        public EnemyBrainData BrainData { get; private set; }
        public IEdgeConnectorListener ConnectorListener { get; }
        public List<BrainProblem> Problems { get; private set; } = new List<BrainProblem>();
        public event Action ProblemsChanged;

        [Serializable]
        private class Clipboard
        {
            public List<EnemyBrainNodeData> nodes = new List<EnemyBrainNodeData>();
            public List<EnemyBrainConnectionData> connections = new List<EnemyBrainConnectionData>();
        }

        public EnemyBrainGraphView(EditorWindow window)
        {
            this.window = window;
            style.flexGrow = 1;
            focusable = true;
            AddToClassList("enemy-brain-graph");

            StyleSheet graphStyle = AssetDatabase.LoadAssetAtPath<StyleSheet>(GraphStylePath);
            if (graphStyle != null)
                styleSheets.Add(graphStyle);

            GridBackground gridBackground = new GridBackground();
            gridBackground.AddToClassList("enemy-brain-grid");
            gridBackground.StretchToParentSize();
            Insert(0, gridBackground);

            this.AddManipulator(new ContentZoomer());
            this.AddManipulator(new ContentDragger());
            this.AddManipulator(new NoAutoPanSelectionDragger());
            this.AddManipulator(new RectangleSelector());

            SetupZoom(ContentZoomer.DefaultMinScale, ContentZoomer.DefaultMaxScale);
            graphViewChanged = OnGraphViewChanged;

            ConnectorListener = new EnemyBrainEdgeConnectorListener(this);
            searchProvider = ScriptableObject.CreateInstance<EnemyBrainNodeSearchProvider>();
            searchProvider.hideFlags = HideFlags.HideAndDontSave;
            searchProvider.Init(window, this);
            nodeCreationRequest = context => OpenNodeSearch(context.screenMousePosition, null);

            serializeGraphElements = SerializeElements;
            canPasteSerializedData = data => data != null && data.StartsWith(ClipboardPrefix, StringComparison.Ordinal);
            unserializeAndPaste = PasteElements;

            miniMap = new MiniMap { anchored = true };
            miniMap.SetPosition(new Rect(10f, 10f, 200f, 140f));
            Add(miniMap);

            RegisterCallback<PointerMoveEvent>(evt => lastMouseWorldPosition = evt.position);
            RegisterCallback<KeyDownEvent>(OnKeyDown);
        }

        public void Dispose()
        {
            if (searchProvider != null)
                UnityEngine.Object.DestroyImmediate(searchProvider);
        }

        public void SetBrainData(EnemyBrainData brainData)
        {
            bool changed = brainData != BrainData;
            BrainData = brainData;
            allBrains = EnemyBrainCatalog.FindBrains();
            LoadGraph();

            // Fit a newly opened brain once its nodes have been laid out.
            if (changed && brainData != null)
                schedule.Execute(() => FrameAll()).StartingIn(60);
        }

        public void Reload()
        {
            LoadGraph();
        }

        public void SetMiniMapVisible(bool visible)
        {
            miniMap.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public override List<Port> GetCompatiblePorts(Port startPort, NodeAdapter nodeAdapter)
        {
            return ports
                .ToList()
                .Where(endPort =>
                    endPort.direction != startPort.direction &&
                    endPort.node != startPort.node)
                .ToList();
        }

        public override void BuildContextualMenu(ContextualMenuPopulateEvent evt)
        {
            base.BuildContextualMenu(evt);

            if (evt.target is GraphView)
            {
                evt.menu.AppendSeparator();
                evt.menu.AppendAction("Frame All", _ => FrameAll());
                evt.menu.AppendAction("Refresh Graph View", _ => LoadGraph());
            }
        }

        private void OnKeyDown(KeyDownEvent evt)
        {
            // Only act on keys pressed over the graph itself, not while typing into a node's field.
            if (BrainData == null || evt.actionKey || evt.altKey || (evt.target != this && evt.target is not Node))
                return;

            switch (evt.keyCode)
            {
                case KeyCode.Space:
                    OpenNodeSearch(ScreenPositionOf(lastMouseWorldPosition), null);
                    break;
                case KeyCode.F:
                    if (selection.Count > 0)
                        FrameSelection();
                    else
                        FrameAll();
                    break;
                case KeyCode.A:
                    FrameAll();
                    break;
                default:
                    return;
            }

            evt.StopPropagation();
        }

        // ---------- Adding nodes ----------

        public void OpenNodeSearch(Vector2 screenPosition, Port pendingPort)
        {
            if (BrainData == null)
                return;

            searchProvider.PendingPort = pendingPort;
            SearchWindow.Open(new SearchWindowContext(screenPosition), searchProvider);
        }

        public void OpenNodeSearchAtCenter()
        {
            OpenNodeSearch(ScreenPositionOf(worldBound.center), null);
        }

        // Opened by dropping a connection in empty space: the new node gets connected to it.
        public void OpenNodeSearchFromDrop(Port fromPort, Vector2 worldPosition)
        {
            OpenNodeSearch(ScreenPositionOf(worldPosition), fromPort);
        }

        private Vector2 ScreenPositionOf(Vector2 worldPosition)
        {
            return window.position.position + window.rootVisualElement.WorldToLocal(worldPosition);
        }

        internal void AddNode(BrainNodeChoice choice, Vector2 graphPosition, Port pendingPort)
        {
            if (BrainData == null || choice == null)
                return;

            ScriptableObject asset = choice.ExistingAsset;
            if (asset == null && choice.NewAssetType != null)
                asset = EnemyBrainCatalog.CreateNodeAsset(choice.NewAssetType, BrainData);

            Undo.RecordObject(BrainData, "Add Enemy Brain Node");
            EnemyBrainNodeData nodeData = new EnemyBrainNodeData
            {
                guid = Guid.NewGuid().ToString(),
                type = choice.NodeType,
                title = asset != null ? asset.name : DefaultTitle(choice.NodeType),
                rule = asset as EnemyBrainRule,
                condition = asset as EnemyBrainCondition,
                editorPosition = SnapPosition(graphPosition)
            };
            BrainData.nodes.Add(nodeData);

            EnemyBrainGraphNode node = AddNodeView(nodeData);
            if (pendingPort != null)
                ConnectToNewNode(pendingPort, node);

            MarkAssetDirty();
            ClearSelection();
            AddToSelection(node);
        }

        private void ConnectToNewNode(Port pendingPort, EnemyBrainGraphNode node)
        {
            if (pendingPort.direction == Direction.Output && node.InputPort != null)
                ConnectPorts(pendingPort, node.InputPort);
            else if (pendingPort.direction == Direction.Input && node.FirstOutputPort != null)
                ConnectPorts(node.FirstOutputPort, pendingPort);
        }

        private void ConnectPorts(Port output, Port input)
        {
            Edge edge = new Edge { output = output, input = input };
            foreach (Edge created in HandleEdgesToCreate(new List<Edge> { edge }))
            {
                created.output.Connect(created);
                created.input.Connect(created);
                AddElement(created);
            }
        }

        private static string DefaultTitle(EnemyBrainNodeType type)
        {
            switch (type)
            {
                case EnemyBrainNodeType.Rule: return "Rule";
                case EnemyBrainNodeType.Condition: return "Condition";
                case EnemyBrainNodeType.PrePlan: return EnemyBrainData.PrePlanSelectorNodeTitle;
                case EnemyBrainNodeType.Comment: return "Comment";
                default: return "Node";
            }
        }

        // ---------- Loading ----------

        private void LoadGraph()
        {
            isLoading = true;
            ClearGraph();

            if (BrainData == null)
            {
                isLoading = false;
                RefreshProblemsNow();
                return;
            }

            Undo.RecordObject(BrainData, "Initialize Enemy Brain Graph");
            BrainData.EnsurePlanNode();
            EditorUtility.SetDirty(BrainData);

            foreach (EnemyBrainNodeData nodeData in BrainData.nodes)
                AddNodeView(nodeData);

            foreach (EnemyBrainConnectionData connection in BrainData.connections.ToList())
            {
                if (connection == null ||
                    !nodeViews.TryGetValue(connection.fromNodeGuid, out EnemyBrainGraphNode fromNode) ||
                    !nodeViews.TryGetValue(connection.toNodeGuid, out EnemyBrainGraphNode toNode))
                {
                    continue;
                }

                Port outputPort = fromNode.GetOutputPort(connection.outputName);
                Port inputPort = toNode.InputPort;
                if (outputPort == null || inputPort == null)
                    continue;

                AddElement(outputPort.ConnectTo(inputPort));
            }

            isLoading = false;
            RefreshProblemsNow();
        }

        private void ClearGraph()
        {
            foreach (GraphElement element in graphElements.ToList())
            {
                if (element != miniMap)
                    RemoveElement(element);
            }

            nodeViews.Clear();
        }

        private EnemyBrainGraphNode AddNodeView(EnemyBrainNodeData nodeData)
        {
            EnemyBrainGraphNode node = new EnemyBrainGraphNode(nodeData, this)
            {
                viewDataKey = nodeData.guid
            };

            nodeData.editorPosition = SnapPosition(nodeData.editorPosition);
            node.SetPosition(new Rect(nodeData.editorPosition, EnemyBrainGraphNode.GetDefaultSize(nodeData.type)));
            AddElement(node);
            nodeViews[nodeData.guid] = node;
            return node;
        }

        // Rebuilds the graph after the current event, for changes that add or remove ports.
        internal void RequestReload()
        {
            schedule.Execute(LoadGraph);
        }

        // ---------- Graph changes ----------

        private GraphViewChange OnGraphViewChanged(GraphViewChange change)
        {
            if (isLoading || BrainData == null)
                return change;

            if (change.elementsToRemove != null)
                change.elementsToRemove = HandleElementsToRemove(change.elementsToRemove);

            if (change.edgesToCreate != null)
                change.edgesToCreate = HandleEdgesToCreate(change.edgesToCreate);

            if (change.movedElements != null)
                SaveMovedElements(change.movedElements);

            return change;
        }

        private List<GraphElement> HandleElementsToRemove(List<GraphElement> elementsToRemove)
        {
            List<GraphElement> allowedElements = new List<GraphElement>();

            foreach (GraphElement element in elementsToRemove)
            {
                if (element is Edge edge)
                {
                    RemoveConnection(edge);
                    allowedElements.Add(element);
                    continue;
                }

                if (element is EnemyBrainGraphNode node)
                {
                    if (node.NodeData.type == EnemyBrainNodeType.Start ||
                        node.NodeData.type == EnemyBrainNodeType.PrePlanStart)
                        continue;

                    RemoveNode(node);
                    allowedElements.Add(element);
                    continue;
                }

                allowedElements.Add(element);
            }

            MarkAssetDirty();
            return allowedElements;
        }

        private List<Edge> HandleEdgesToCreate(List<Edge> edges)
        {
            Undo.RecordObject(BrainData, "Connect Enemy Brain Nodes");

            List<Edge> allowedEdges = new List<Edge>();
            foreach (Edge edge in edges)
            {
                if (edge.output?.node is not EnemyBrainGraphNode fromNode ||
                    edge.input?.node is not EnemyBrainGraphNode toNode)
                {
                    continue;
                }

                string outputName = edge.output.userData as string ?? EnemyBrainData.RuleOutputName;
                bool alreadyConnected = BrainData.connections.Any(connection =>
                    connection != null &&
                    connection.fromNodeGuid == fromNode.NodeData.guid &&
                    connection.toNodeGuid == toNode.NodeData.guid &&
                    connection.outputName == outputName);

                if (alreadyConnected)
                    continue;

                allowedEdges.Add(edge);
                BrainData.connections.Add(new EnemyBrainConnectionData
                {
                    fromNodeGuid = fromNode.NodeData.guid,
                    toNodeGuid = toNode.NodeData.guid,
                    outputName = outputName
                });
            }

            MarkAssetDirty();
            return allowedEdges;
        }

        internal void SaveMovedElements(IReadOnlyList<GraphElement> movedElements)
        {
            if (isLoading || BrainData == null || movedElements == null || movedElements.Count == 0)
                return;

            Undo.RecordObject(BrainData, "Move Enemy Brain Node");

            foreach (GraphElement element in movedElements)
            {
                if (element is not EnemyBrainGraphNode node)
                    continue;

                Rect position = node.GetPosition();
                position.position = SnapPosition(position.position);
                node.SetPosition(position);
                node.NodeData.editorPosition = position.position;
            }

            MarkAssetDirty();
        }

        internal static Vector2 SnapPosition(Vector2 position)
        {
            return new Vector2(
                Mathf.Round(position.x / GridSpacing) * GridSpacing,
                Mathf.Round(position.y / GridSpacing) * GridSpacing);
        }

        internal IReadOnlyList<string> PlanOutputNames =>
            BrainData != null ? BrainData.GetPlanOutputNames() : new[] { EnemyBrainData.DefaultPlanOutputName };

        internal void UpdatePrePlanOption(EnemyBrainNodeData nodeData, string option)
        {
            if (BrainData == null || nodeData == null)
                return;

            Undo.RecordObject(BrainData, "Change Enemy Preplan Option");
            BrainData.SetPrePlanOption(nodeData, option);
            MarkAssetDirty();
            RequestReload();
        }

        internal void UpdateComment(EnemyBrainNodeData nodeData, string comment)
        {
            if (BrainData == null || nodeData == null)
                return;

            Undo.RecordObject(BrainData, "Edit Enemy Brain Comment");
            nodeData.comment = comment ?? string.Empty;
            MarkAssetDirty();
        }

        internal void AssignAsset(EnemyBrainNodeData nodeData, UnityEngine.Object asset)
        {
            if (BrainData == null || nodeData == null)
                return;

            Undo.RecordObject(BrainData, "Change Enemy Brain Node Asset");
            if (nodeData.type == EnemyBrainNodeType.Rule)
                nodeData.rule = asset as EnemyBrainRule;
            else if (nodeData.type == EnemyBrainNodeType.Condition)
                nodeData.condition = asset as EnemyBrainCondition;

            nodeData.title = asset != null ? asset.name : DefaultTitle(nodeData.type);
            MarkAssetDirty();
            RequestReload();
        }

        private void RemoveConnection(Edge edge)
        {
            if (edge.output?.node is not EnemyBrainGraphNode fromNode ||
                edge.input?.node is not EnemyBrainGraphNode toNode)
            {
                return;
            }

            Undo.RecordObject(BrainData, "Disconnect Enemy Brain Nodes");
            string outputName = edge.output.userData as string ?? EnemyBrainData.RuleOutputName;
            BrainData.connections.RemoveAll(connection =>
                connection == null ||
                connection.fromNodeGuid == fromNode.NodeData.guid &&
                connection.toNodeGuid == toNode.NodeData.guid &&
                connection.outputName == outputName);
        }

        private void RemoveNode(EnemyBrainGraphNode node)
        {
            Undo.RecordObject(BrainData, "Delete Enemy Brain Node");

            bool removedPrePlanOption = node.NodeData.type == EnemyBrainNodeType.PrePlan;
            if (removedPrePlanOption)
                BrainData.SetPrePlanOption(node.NodeData, string.Empty);

            BrainData.nodes.Remove(node.NodeData);
            BrainData.connections.RemoveAll(connection =>
                connection == null ||
                connection.fromNodeGuid == node.NodeData.guid ||
                connection.toNodeGuid == node.NodeData.guid);
            nodeViews.Remove(node.NodeData.guid);

            if (removedPrePlanOption)
                RequestReload();
        }

        internal void MarkAssetDirty()
        {
            if (isLoading || BrainData == null)
                return;

            EditorUtility.SetDirty(BrainData);
            QueueProblemRefresh();
        }

        // ---------- Shared assets ----------

        // Other nodes in this brain, and other brains, that use the same rule or condition asset.
        internal (int otherNodesHere, List<string> otherBrains) GetUses(UnityEngine.Object asset, EnemyBrainNodeData exceptNode)
        {
            if (asset == null || BrainData == null)
                return (0, new List<string>());

            int here = BrainData.nodes.Count(node => node != null && node != exceptNode && Uses(node, asset));
            List<string> others = allBrains
                .Where(brain => brain != null && brain != BrainData && brain.nodes != null && brain.nodes.Any(node => node != null && Uses(node, asset)))
                .Select(brain => brain.name)
                .ToList();
            return (here, others);
        }

        private static bool Uses(EnemyBrainNodeData node, UnityEngine.Object asset)
        {
            return (node.rule != null && node.rule == asset) || (node.condition != null && node.condition == asset);
        }

        // Gives the node its own copy of its asset, so changing it doesn't change other nodes or brains.
        internal void MakeUnique(EnemyBrainGraphNode node)
        {
            if (node.AssignedAsset is not ScriptableObject asset || BrainData == null)
                return;

            ScriptableObject copy = EnemyBrainCatalog.CopyNodeAsset(asset, BrainData);
            if (copy == null)
                return;

            allBrains = EnemyBrainCatalog.FindBrains();
            AssignAsset(node.NodeData, copy);
        }

        // ---------- Copy and paste ----------

        private string SerializeElements(IEnumerable<GraphElement> elements)
        {
            List<EnemyBrainNodeData> nodes = elements
                .OfType<EnemyBrainGraphNode>()
                .Select(node => node.NodeData)
                .Where(node => node.type != EnemyBrainNodeType.Start && node.type != EnemyBrainNodeType.PrePlanStart)
                .ToList();
            HashSet<string> guids = new HashSet<string>(nodes.Select(node => node.guid));

            Clipboard clipboard = new Clipboard
            {
                nodes = nodes,
                connections = BrainData?.connections
                    .Where(connection => connection != null && guids.Contains(connection.fromNodeGuid) && guids.Contains(connection.toNodeGuid))
                    .ToList() ?? new List<EnemyBrainConnectionData>()
            };

            return ClipboardPrefix + EditorJsonUtility.ToJson(clipboard);
        }

        private void PasteElements(string operationName, string data)
        {
            if (BrainData == null || string.IsNullOrEmpty(data))
                return;

            Clipboard clipboard = new Clipboard();
            EditorJsonUtility.FromJsonOverwrite(data.Substring(ClipboardPrefix.Length), clipboard);
            if (clipboard.nodes.Count == 0)
                return;

            Undo.RecordObject(BrainData, operationName + " Enemy Brain Nodes");

            // Pasted copies get new ids and sit a little down and right of the originals.
            Dictionary<string, string> newGuids = new Dictionary<string, string>();
            Vector2 offset = new Vector2(GridSpacing * 3f, GridSpacing * 3f);
            foreach (EnemyBrainNodeData node in clipboard.nodes)
            {
                string guid = Guid.NewGuid().ToString();
                newGuids[node.guid] = guid;
                node.guid = guid;
                node.editorPosition = SnapPosition(node.editorPosition + offset);
                BrainData.nodes.Add(node);
            }

            foreach (EnemyBrainConnectionData connection in clipboard.connections)
            {
                if (newGuids.TryGetValue(connection.fromNodeGuid, out string from) &&
                    newGuids.TryGetValue(connection.toNodeGuid, out string to))
                {
                    BrainData.connections.Add(new EnemyBrainConnectionData
                    {
                        fromNodeGuid = from,
                        toNodeGuid = to,
                        outputName = connection.outputName
                    });
                }
            }

            EditorUtility.SetDirty(BrainData);
            LoadGraph();

            ClearSelection();
            foreach (string guid in newGuids.Values)
            {
                if (nodeViews.TryGetValue(guid, out EnemyBrainGraphNode node))
                    AddToSelection(node);
            }
        }

        // ---------- Problems ----------

        public void FocusNode(string guid)
        {
            if (string.IsNullOrEmpty(guid) || !nodeViews.TryGetValue(guid, out EnemyBrainGraphNode node))
                return;

            ClearSelection();
            AddToSelection(node);
            FrameSelection();
        }

        private void QueueProblemRefresh()
        {
            if (problemsQueued)
                return;

            problemsQueued = true;
            schedule.Execute(RefreshProblemsNow);
        }

        private void RefreshProblemsNow()
        {
            problemsQueued = false;
            Problems = FindProblems();

            foreach (EnemyBrainGraphNode node in nodeViews.Values)
            {
                node.SetProblems(Problems
                    .Where(problem => problem.NodeGuid == node.NodeData.guid)
                    .Select(problem => problem.Message)
                    .ToList());
            }

            ProblemsChanged?.Invoke();
        }

        private List<BrainProblem> FindProblems()
        {
            List<BrainProblem> problems = new List<BrainProblem>();
            if (BrainData?.nodes == null)
                return problems;

            EnemyBrainNodeData planNode = BrainData.nodes.FirstOrDefault(node => node != null && node.type == EnemyBrainNodeType.Start);
            EnemyBrainNodeData prePlanNode = BrainData.nodes.FirstOrDefault(node => node != null && node.type == EnemyBrainNodeType.PrePlanStart);
            HashSet<string> fromPlan = Reachable(planNode);
            HashSet<string> fromPrePlan = Reachable(prePlanNode);

            if (planNode != null && !BrainData.connections.Any(connection => connection != null && connection.fromNodeGuid == planNode.guid))
                problems.Add(Problem(planNode, "Nothing is connected to Plan, so this enemy never plans an action.", true));

            if (planNode != null)
            {
                foreach (string option in BrainData.GetPlanOutputNames().Skip(1))
                {
                    bool connected = BrainData.connections.Any(connection =>
                        connection != null && connection.fromNodeGuid == planNode.guid && connection.outputName == option);
                    if (!connected)
                        problems.Add(Problem(planNode, "Plan's \"" + option + "\" output isn't connected, so turns that pre-plan \"" + option + "\" do nothing.", false));
                }
            }

            foreach (EnemyBrainNodeData node in BrainData.nodes)
            {
                if (node == null)
                    continue;

                string name = string.IsNullOrEmpty(node.title) ? DefaultTitle(node.type) : node.title;
                switch (node.type)
                {
                    case EnemyBrainNodeType.Rule:
                        if (node.rule == null)
                            problems.Add(Problem(node, "A rule node has no rule picked.", true));
                        if (!fromPlan.Contains(node.guid))
                        {
                            problems.Add(Problem(node, fromPrePlan.Contains(node.guid)
                                ? "\"" + name + "\" is only reached from Pre Plan, where rules don't run."
                                : "\"" + name + "\" isn't connected to Plan, so it never runs.", false));
                        }
                        break;

                    case EnemyBrainNodeType.Condition:
                        if (node.condition == null)
                            problems.Add(Problem(node, "A condition node has no condition picked.", true));
                        if (!fromPlan.Contains(node.guid) && !fromPrePlan.Contains(node.guid))
                            problems.Add(Problem(node, "\"" + name + "\" isn't connected to Plan or Pre Plan, so it never runs.", false));
                        break;

                    case EnemyBrainNodeType.PrePlan:
                        if (string.IsNullOrWhiteSpace(node.prePlanOption))
                            problems.Add(Problem(node, "A Preplan node has no option name.", false));
                        else if (!fromPrePlan.Contains(node.guid))
                            problems.Add(Problem(node, "The \"" + node.prePlanOption + "\" Preplan node isn't reached from Pre Plan, so it's never picked.", false));
                        break;
                }
            }

            return problems
                .OrderBy(problem => problem.IsError ? 0 : 1)
                .ToList();
        }

        // Every node a start node leads to, through any output.
        private HashSet<string> Reachable(EnemyBrainNodeData start)
        {
            HashSet<string> reached = new HashSet<string>();
            if (start == null)
                return reached;

            Queue<string> queue = new Queue<string>();
            queue.Enqueue(start.guid);
            while (queue.Count > 0)
            {
                string guid = queue.Dequeue();
                if (!reached.Add(guid))
                    continue;

                foreach (EnemyBrainConnectionData connection in BrainData.connections)
                {
                    if (connection != null && connection.fromNodeGuid == guid && !string.IsNullOrEmpty(connection.toNodeGuid))
                        queue.Enqueue(connection.toNodeGuid);
                }
            }

            return reached;
        }

        private static BrainProblem Problem(EnemyBrainNodeData node, string message, bool isError)
        {
            return new BrainProblem { NodeGuid = node.guid, Message = message, IsError = isError };
        }
    }

    // Like Unity's default edge listener, but dropping a connection in empty space opens the Add
    // Node menu, and the node you pick gets connected to it.
    internal sealed class EnemyBrainEdgeConnectorListener : IEdgeConnectorListener
    {
        private readonly EnemyBrainGraphView graphView;

        public EnemyBrainEdgeConnectorListener(EnemyBrainGraphView graphView)
        {
            this.graphView = graphView;
        }

        public void OnDropOutsidePort(Edge edge, Vector2 position)
        {
            Port fromPort = edge.output != null && edge.input == null ? edge.output : edge.input;
            if (fromPort != null)
                graphView.OpenNodeSearchFromDrop(fromPort, position);
        }

        public void OnDrop(GraphView view, Edge edge)
        {
            List<Edge> edgesToCreate = new List<Edge> { edge };
            if (view.graphViewChanged != null)
                edgesToCreate = view.graphViewChanged(new GraphViewChange { edgesToCreate = edgesToCreate }).edgesToCreate;

            foreach (Edge created in edgesToCreate)
            {
                view.AddElement(created);
                created.input.Connect(created);
                created.output.Connect(created);
            }
        }
    }

    // A port whose connections go through EnemyBrainEdgeConnectorListener.
    internal sealed class EnemyBrainPort : Port
    {
        private EnemyBrainPort(Direction direction)
            : base(Orientation.Horizontal, direction, Capacity.Multi, typeof(bool))
        {
        }

        public static EnemyBrainPort Create(Direction direction, IEdgeConnectorListener listener)
        {
            EnemyBrainPort port = new EnemyBrainPort(direction);
            port.m_EdgeConnector = new EdgeConnector<Edge>(listener);
            port.AddManipulator(port.m_EdgeConnector);
            return port;
        }
    }

    public class EnemyBrainGraphNode : Node
    {
        public static readonly Vector2 DefaultSize = new Vector2(165f, 120f);
        private static readonly CustomStyleProperty<Color> NodeColorProperty =
            new CustomStyleProperty<Color>("--enemy-brain-node-color");
        private const float AssetNodeWidth = 230f;
        private const float PrePlanNodeWidth = 240f;
        private const float CommentNodeWidth = 210f;
        private const float CommentNodeHeight = 126f;
        private const int SummaryValueCount = 4;

        private readonly EnemyBrainGraphView owner;
        private readonly Dictionary<string, Port> outputPorts = new();
        private Color? categoryColor;
        private Image problemIcon;
        private Label summaryLabel;

        public EnemyBrainNodeData NodeData { get; }
        public Port InputPort { get; private set; }
        public Port FirstOutputPort => outputContainer.Children().OfType<Port>().FirstOrDefault();

        public UnityEngine.Object AssignedAsset => NodeData.type switch
        {
            EnemyBrainNodeType.Rule => NodeData.rule,
            EnemyBrainNodeType.Condition => NodeData.condition,
            _ => null
        };

        public static Vector2 GetDefaultSize(EnemyBrainNodeType nodeType)
        {
            return nodeType switch
            {
                EnemyBrainNodeType.Rule => new Vector2(AssetNodeWidth, DefaultSize.y),
                EnemyBrainNodeType.Condition => new Vector2(AssetNodeWidth, DefaultSize.y),
                EnemyBrainNodeType.PrePlan => new Vector2(PrePlanNodeWidth, DefaultSize.y),
                EnemyBrainNodeType.Comment => new Vector2(CommentNodeWidth, CommentNodeHeight),
                _ => DefaultSize
            };
        }

        public EnemyBrainGraphNode(EnemyBrainNodeData nodeData, EnemyBrainGraphView owner)
        {
            NodeData = nodeData;
            this.owner = owner;
            title = GetNodeTitle();
            AddToClassList("enemy-brain-node");
            AddToClassList(GetNodeTypeClass(NodeData.type));
            mainContainer.AddToClassList("enemy-brain-node__main");
            inputContainer.AddToClassList("enemy-brain-node__ports");
            outputContainer.AddToClassList("enemy-brain-node__ports");
            extensionContainer.AddToClassList("enemy-brain-node__extension");

            // Rules take their kind's color (attack, move, utility) instead of one rule color.
            UnityEngine.Object asset = AssignedAsset;
            if (asset != null)
                categoryColor = EnemyBrainCatalog.CategoryColor(EnemyBrainCatalog.CategoryOf(asset.GetType()));
            if (categoryColor.HasValue)
                titleContainer.style.backgroundColor = categoryColor.Value;
            RegisterCallback<CustomStyleResolvedEvent>(ApplyNodeTypeColor);

            float nodeWidth = GetDefaultSize(NodeData.type).x;
            style.width = nodeWidth;
            style.minWidth = nodeWidth;
            style.maxWidth = nodeWidth;

            problemIcon = new Image { image = EditorGUIUtility.IconContent("console.warnicon.sml").image };
            problemIcon.style.width = 16f;
            problemIcon.style.height = 16f;
            problemIcon.style.alignSelf = Align.Center;
            problemIcon.style.marginRight = 4f;
            problemIcon.style.display = DisplayStyle.None;
            titleContainer.Insert(1, problemIcon);

            BuildPorts();
            BuildInspectorControls();

            RefreshExpandedState();
            RefreshPorts();
        }

        public override void SetPosition(Rect newPosition)
        {
            base.SetPosition(newPosition);
            style.height = StyleKeyword.Auto;
            style.minHeight = NodeData != null
                ? GetDefaultSize(NodeData.type).y
                : DefaultSize.y;
        }

        internal static string GetNodeTypeClass(EnemyBrainNodeType nodeType)
        {
            return nodeType switch
            {
                EnemyBrainNodeType.Start => "enemy-brain-node--start",
                EnemyBrainNodeType.Rule => "enemy-brain-node--rule",
                EnemyBrainNodeType.Condition => "enemy-brain-node--condition",
                EnemyBrainNodeType.PrePlanStart => "enemy-brain-node--preplan-start",
                EnemyBrainNodeType.PrePlan => "enemy-brain-node--preplan",
                EnemyBrainNodeType.Comment => "enemy-brain-node--comment",
                _ => "enemy-brain-node--unknown"
            };
        }

        public void SetProblems(List<string> messages)
        {
            bool any = messages != null && messages.Count > 0;
            problemIcon.style.display = any ? DisplayStyle.Flex : DisplayStyle.None;
            problemIcon.tooltip = any ? string.Join("\n", messages) : null;
        }

        private void ApplyNodeTypeColor(CustomStyleResolvedEvent evt)
        {
            if (categoryColor.HasValue)
            {
                titleContainer.style.backgroundColor = categoryColor.Value;
                return;
            }

            if (evt.customStyle.TryGetValue(NodeColorProperty, out Color nodeColor))
                titleContainer.style.backgroundColor = nodeColor;
        }

        public Port GetOutputPort(string outputName)
        {
            if (string.IsNullOrEmpty(outputName))
                outputName = EnemyBrainData.RuleOutputName;

            return outputPorts.TryGetValue(outputName, out Port port) ? port : null;
        }

        public override void BuildContextualMenu(ContextualMenuPopulateEvent evt)
        {
            UnityEngine.Object asset = AssignedAsset;
            if (asset != null)
            {
                string kind = NodeData.type == EnemyBrainNodeType.Rule ? "Rule" : "Condition";
                evt.menu.AppendAction("Select " + kind + " Asset", _ =>
                {
                    Selection.activeObject = asset;
                    EditorGUIUtility.PingObject(asset);
                });

                (int here, List<string> others) = owner.GetUses(asset, NodeData);
                evt.menu.AppendAction("Make Unique Copy", _ => owner.MakeUnique(this),
                    _ => here + others.Count > 0 ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
                evt.menu.AppendSeparator();
            }

            base.BuildContextualMenu(evt);
        }

        private string GetNodeTitle()
        {
            switch (NodeData.type)
            {
                case EnemyBrainNodeType.Start: return EnemyBrainData.PlanNodeTitle;
                case EnemyBrainNodeType.PrePlanStart: return EnemyBrainData.PrePlanNodeTitle;
                case EnemyBrainNodeType.PrePlan: return EnemyBrainData.PrePlanSelectorNodeTitle;
                case EnemyBrainNodeType.Comment: return "Comment";
                case EnemyBrainNodeType.Rule:
                case EnemyBrainNodeType.Condition:
                    UnityEngine.Object asset = AssignedAsset;
                    if (asset != null)
                        return asset.name;
                    return NodeData.type == EnemyBrainNodeType.Rule ? "Rule (empty)" : "Condition (empty)";
                default:
                    return "Node";
            }
        }

        private void BuildPorts()
        {
            if (NodeData.type != EnemyBrainNodeType.Start &&
                NodeData.type != EnemyBrainNodeType.PrePlanStart &&
                NodeData.type != EnemyBrainNodeType.Comment)
            {
                InputPort = EnemyBrainPort.Create(Direction.Input, owner.ConnectorListener);
                InputPort.portName = "In";
                inputContainer.Add(InputPort);
            }

            switch (NodeData.type)
            {
                case EnemyBrainNodeType.Start:
                    foreach (string outputName in owner.PlanOutputNames)
                        AddOutputPort(outputName);
                    break;
                case EnemyBrainNodeType.PrePlanStart:
                case EnemyBrainNodeType.Rule:
                    AddOutputPort(EnemyBrainData.RuleOutputName);
                    break;
                case EnemyBrainNodeType.Condition:
                    IReadOnlyList<string> conditionOutputNames = NodeData.condition?.GetOutputNames();
                    if (conditionOutputNames == null || conditionOutputNames.Count == 0)
                    {
                        AddOutputPort(EnemyBrainData.ConditionTrueOutputName);
                        AddOutputPort(EnemyBrainData.ConditionFalseOutputName);
                        break;
                    }

                    foreach (string outputName in conditionOutputNames)
                        AddOutputPort(outputName);
                    break;
            }
        }

        private void AddOutputPort(string outputName)
        {
            if (string.IsNullOrWhiteSpace(outputName) || outputPorts.ContainsKey(outputName))
                return;

            Port outputPort = EnemyBrainPort.Create(Direction.Output, owner.ConnectorListener);
            outputPort.portName = outputName;
            outputPort.userData = outputName;
            outputContainer.Add(outputPort);
            outputPorts[outputName] = outputPort;
        }

        private void BuildInspectorControls()
        {
            switch (NodeData.type)
            {
                case EnemyBrainNodeType.Start:
                case EnemyBrainNodeType.PrePlanStart:
                    return;
                case EnemyBrainNodeType.PrePlan:
                    BuildPrePlanControls();
                    return;
                case EnemyBrainNodeType.Comment:
                    BuildCommentControls();
                    return;
                default:
                    BuildAssetControls();
                    return;
            }
        }

        // A rule or condition node: what kind it is, the asset, whether it's shared, a summary of its
        // values, and its settings to edit in place.
        private void BuildAssetControls()
        {
            UnityEngine.Object asset = AssignedAsset;
            bool isRule = NodeData.type == EnemyBrainNodeType.Rule;

            Label kindLabel = MutedLabel(asset != null
                ? EnemyBrainCatalog.DisplayNameOf(asset.GetType()) + " · " +
                  EnemyBrainCatalog.CategoryLabel(EnemyBrainCatalog.CategoryOf(asset.GetType())) +
                  (isRule ? " rule" : "")
                : "Pick a " + (isRule ? "rule" : "condition") + " asset, or drop one here.");
            kindLabel.style.marginTop = 3f;
            kindLabel.style.marginLeft = 4f;
            kindLabel.style.marginRight = 4f;
            extensionContainer.Add(kindLabel);

            ObjectField objectField = new ObjectField
            {
                objectType = isRule ? typeof(EnemyBrainRule) : typeof(EnemyBrainCondition),
                allowSceneObjects = false,
                value = asset
            };
            objectField.labelElement.style.display = DisplayStyle.None;
            objectField.style.minWidth = 0f;
            objectField.style.flexShrink = 1f;
            objectField.style.marginTop = 3f;
            objectField.RegisterValueChangedCallback(evt => owner.AssignAsset(NodeData, evt.newValue));
            extensionContainer.Add(objectField);

            if (asset == null)
                return;

            AddSharedNote(asset);

            SerializedObject assetObject = new SerializedObject(asset);
            summaryLabel = MutedLabel(BuildSummary(assetObject));
            summaryLabel.style.marginLeft = 4f;
            summaryLabel.style.marginRight = 4f;
            summaryLabel.style.marginTop = 3f;
            extensionContainer.Add(summaryLabel);

            Foldout settings = new Foldout { text = "Settings", value = false };
            settings.viewDataKey = NodeData.guid + "-settings";
            settings.AddToClassList("enemy-brain-node__settings");
            settings.style.marginTop = 2f;

            SerializedProperty property = assetObject.GetIterator();
            bool enterChildren = true;
            while (property.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (property.propertyPath == "m_Script")
                    continue;

                settings.Add(new PropertyField(property.Copy()));
            }

            settings.Bind(assetObject);
            settings.TrackSerializedObjectValue(assetObject, OnAssetValuesChanged);
            extensionContainer.Add(settings);
        }

        private void AddSharedNote(UnityEngine.Object asset)
        {
            (int here, List<string> others) = owner.GetUses(asset, NodeData);
            if (here == 0 && others.Count == 0)
                return;

            List<string> parts = new List<string>();
            if (here > 0)
                parts.Add(here == 1 ? "1 other node here" : here + " other nodes here");
            if (others.Count > 0)
                parts.Add(string.Join(", ", others));

            VisualElement row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginTop = 3f;
            row.style.marginLeft = 4f;

            Label note = MutedLabel("Shared with " + string.Join(" and ", parts) + ". Changes apply there too.");
            note.style.flexShrink = 1f;
            note.style.flexGrow = 1f;
            note.style.color = new Color(0.95f, 0.75f, 0.4f);
            row.Add(note);

            Button unique = new Button(() => owner.MakeUnique(this))
            {
                text = "Make Unique",
                tooltip = "Give this node its own copy of the asset, in this brain's folder."
            };
            unique.style.fontSize = 10f;
            row.Add(unique);

            extensionContainer.Add(row);
        }

        private void OnAssetValuesChanged(SerializedObject assetObject)
        {
            if (summaryLabel != null)
                summaryLabel.text = BuildSummary(assetObject);

            // A condition's outputs can depend on its values (like a Cycle's option count).
            if (NodeData.type == EnemyBrainNodeType.Condition && NodeData.condition != null)
            {
                IReadOnlyList<string> outputs = NodeData.condition.GetOutputNames();
                if (outputs != null && !outputs.SequenceEqual(outputPorts.Keys))
                    owner.RequestReload();
            }
        }

        // The first few of the asset's values, like "Damage 10 · Range 1 · Target Selector Player".
        private static string BuildSummary(SerializedObject assetObject)
        {
            assetObject.Update();
            List<string> values = new List<string>();
            SerializedProperty property = assetObject.GetIterator();
            bool enterChildren = true;
            int total = 0;
            while (property.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (property.propertyPath == "m_Script")
                    continue;

                total++;
                if (values.Count < SummaryValueCount)
                    values.Add(property.displayName + " " + ValueText(property));
            }

            if (total == 0)
                return "No settings";

            return string.Join(" · ", values) + (total > values.Count ? " · …" : "");
        }

        private void BuildPrePlanControls()
        {
            TextField optionField = new TextField("Option")
            {
                isDelayed = true,
                value = NodeData.prePlanOption,
                tooltip = "Adds this value as an output on the Plan node."
            };
            optionField.style.width = Length.Percent(100f);
            optionField.style.marginTop = 4f;
            optionField.style.marginBottom = 4f;
            optionField.RegisterValueChangedCallback(evt =>
            {
                string normalizedOption = EnemyBrainData.NormalizePrePlanOption(evt.newValue);
                optionField.SetValueWithoutNotify(normalizedOption);
                owner.UpdatePrePlanOption(NodeData, normalizedOption);
            });

            extensionContainer.Add(optionField);
        }

        private void BuildCommentControls()
        {
            TextField commentField = new TextField
            {
                isDelayed = true,
                multiline = true,
                value = NodeData.comment ?? string.Empty,
                tooltip = "Editor-only note. Comment nodes have no gameplay effect."
            };
            commentField.style.width = Length.Percent(100f);
            commentField.style.height = 84f;
            commentField.style.marginTop = 4f;
            commentField.style.marginBottom = 4f;
            commentField.RegisterValueChangedCallback(evt => owner.UpdateComment(NodeData, evt.newValue));

            extensionContainer.Add(commentField);
        }

        private static Label MutedLabel(string text)
        {
            Label label = new Label(text);
            label.style.fontSize = 10f;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.opacity = 0.85f;
            return label;
        }

        private static string ValueText(SerializedProperty property)
        {
            switch (property.propertyType)
            {
                case SerializedPropertyType.Integer:
                    return property.intValue.ToString();
                case SerializedPropertyType.Boolean:
                    return property.boolValue ? "on" : "off";
                case SerializedPropertyType.Float:
                    return property.floatValue.ToString("0.###");
                case SerializedPropertyType.String:
                    return string.IsNullOrEmpty(property.stringValue) ? "\"\"" : property.stringValue;
                case SerializedPropertyType.Enum:
                    return property.enumValueIndex >= 0 && property.enumValueIndex < property.enumDisplayNames.Length
                        ? property.enumDisplayNames[property.enumValueIndex]
                        : property.intValue.ToString();
                case SerializedPropertyType.ObjectReference:
                    return property.objectReferenceValue != null ? property.objectReferenceValue.name : "None";
                case SerializedPropertyType.Vector2Int:
                    return property.vector2IntValue.ToString();
                case SerializedPropertyType.Vector2:
                    return property.vector2Value.ToString();
                default:
                    return property.isArray ? property.arraySize + " items" : property.type;
            }
        }
    }

    public class NoAutoPanSelectionDragger : MouseManipulator
    {
        private bool active;
        private Vector2 dragStartGraphMousePosition;
        private readonly List<GraphElement> draggedElements = new();
        private readonly Dictionary<GraphElement, Rect> startingPositions = new();

        public NoAutoPanSelectionDragger()
        {
            activators.Add(new ManipulatorActivationFilter
            {
                button = MouseButton.LeftMouse
            });
        }

        protected override void RegisterCallbacksOnTarget()
        {
            target.RegisterCallback<MouseDownEvent>(OnMouseDown);
            target.RegisterCallback<MouseMoveEvent>(OnMouseMove);
            target.RegisterCallback<MouseUpEvent>(OnMouseUp);
            target.RegisterCallback<MouseCaptureOutEvent>(OnMouseCaptureOut);
        }

        protected override void UnregisterCallbacksFromTarget()
        {
            target.UnregisterCallback<MouseDownEvent>(OnMouseDown);
            target.UnregisterCallback<MouseMoveEvent>(OnMouseMove);
            target.UnregisterCallback<MouseUpEvent>(OnMouseUp);
            target.UnregisterCallback<MouseCaptureOutEvent>(OnMouseCaptureOut);
        }

        private void OnMouseDown(MouseDownEvent evt)
        {
            if (active)
            {
                evt.StopImmediatePropagation();
                return;
            }

            if (evt.button != (int)MouseButton.LeftMouse || target is not GraphView graphView)
                return;

            // The click usually lands on a label or container inside the node, not on the node itself.
            GraphElement clickedElement = FindClickedElement(evt.target as VisualElement, out bool onControl);

            // Empty canvas, ports and edges are left to the other manipulators.
            if (clickedElement == null || !clickedElement.IsMovable())
                return;

            // A click inside a node never starts a selection rectangle. Fields, buttons and foldouts in
            // the node handle their own clicks, and shift or ctrl clicks only change the selection.
            if (onControl || !CanStartManipulation(evt))
            {
                evt.StopImmediatePropagation();
                return;
            }

            draggedElements.Clear();

            foreach (ISelectable selectable in graphView.selection)
            {
                if (selectable is GraphElement graphElement && graphElement.IsMovable())
                    draggedElements.Add(graphElement);
            }

            if (!draggedElements.Contains(clickedElement) && clickedElement.IsMovable())
            {
                graphView.ClearSelection();
                graphView.AddToSelection(clickedElement);
                draggedElements.Add(clickedElement);
            }

            if (draggedElements.Count == 0)
            {
                evt.StopImmediatePropagation();
                return;
            }

            startingPositions.Clear();
            foreach (GraphElement element in draggedElements)
                startingPositions[element] = element.GetPosition();

            active = true;
            dragStartGraphMousePosition = graphView.contentViewContainer.WorldToLocal(evt.mousePosition);

            target.CaptureMouse();
            evt.StopImmediatePropagation();
        }

        // The node (or other graph element) the picked element belongs to, and whether the pick went
        // through a field, button or other control on the way up to it.
        private static GraphElement FindClickedElement(VisualElement picked, out bool onControl)
        {
            onControl = false;
            for (VisualElement element = picked; element != null; element = element.parent)
            {
                if (element is GraphElement graphElement)
                    return graphElement;

                if (element.focusable || element is Button)
                    onControl = true;
            }

            return null;
        }

        private void OnMouseMove(MouseMoveEvent evt)
        {
            if (!active || !target.HasMouseCapture())
                return;

            if (target is not GraphView graphView)
                return;

            Vector2 graphMousePosition =
                graphView.contentViewContainer.WorldToLocal(evt.mousePosition);
            Vector2 delta = graphMousePosition - dragStartGraphMousePosition;

            foreach (GraphElement element in draggedElements.ToList())
            {
                if (!startingPositions.TryGetValue(element, out Rect position))
                    continue;

                position.position = EnemyBrainGraphView.SnapPosition(position.position + delta);
                element.SetPosition(position);
            }

            evt.StopImmediatePropagation();
        }

        private void OnMouseUp(MouseUpEvent evt)
        {
            if (!active || !CanStopManipulation(evt))
                return;

            StopDragging(evt);
        }

        private void OnMouseCaptureOut(MouseCaptureOutEvent evt)
        {
            if (active && target is EnemyBrainGraphView graphView)
                graphView.SaveMovedElements(draggedElements);

            active = false;
            draggedElements.Clear();
            startingPositions.Clear();
        }

        private void StopDragging(EventBase evt)
        {
            if (target is EnemyBrainGraphView graphView)
                graphView.SaveMovedElements(draggedElements);

            active = false;
            draggedElements.Clear();
            startingPositions.Clear();

            if (target.HasMouseCapture())
                target.ReleaseMouse();

            evt.StopImmediatePropagation();
        }
    }
}
