using System;
using System.Collections.Generic;
using Entities.Enemies;
using ScriptableObjects;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace GridRoguelike.EditorTools
{
    // Draws one enemy the way the game builds it: an instance of the base enemy prefab with an Enemies
    // Database entry applied by EnemyRig, alone in its own preview scene. The live preview also shows the
    // enemy's real health bar and the prefab's example intent bubble, as they sit in game. A line through
    // each of those, and through the status icon row, can be dragged up or down to change its height.
    internal sealed class EnemyPreview : IDisposable
    {
        private static readonly Color Background = new Color(0.17f, 0.18f, 0.2f, 1f);
        private static readonly Color HealthBarColor = new Color(1f, 0.42f, 0.42f);
        private static readonly Color StatusIconsColor = new Color(1f, 0.8f, 0.3f);
        private static readonly Color IntentColor = new Color(0.45f, 0.8f, 1f);
        private static readonly Color HexCentreColor = new Color(1f, 1f, 1f, 0.35f);
        private static readonly int GuideDragHint = "EnemyPreviewGuideDrag".GetHashCode();

        // How close to a line, in pixels, the mouse has to be to grab it.
        private const float GrabDistance = 6f;

        private static GUIStyle _guideLabel;
        private static GUIStyle _hintLabel;

        // Thumbnails show only the character; the live preview shows its health bar, status icons and intent too.
        private readonly bool _withUi;

        private PreviewRenderUtility _utility;
        private EnemyRig _prefab;
        private EnemyRig _rig;
        private string _appliedEntry;
        private Bounds _characterBounds;
        private double _lastDrawTime;

        // What the camera framed last time, kept still while a line is dragged so it stays under the mouse.
        private Bounds _frame;
        private bool _frameFrozen;

        private sealed class Guide
        {
            public string Label;
            public Color Color;
            public string Field;      // entry field the line moves; null for the hex centre, which can't move
            public Transform Moves;   // what that field positions
            public Bounds World;      // what's actually drawn there
            public Rect Box;          // World, in preview-rect pixels
            public float LineY;       // centre of Box, in preview-rect pixels
            public float ValuePerPixel;
        }

        private readonly List<Guide> _guides = new List<Guide>();

        // Sprite and 3D-text copies of the intent bubble, since the preview camera can't draw its UI canvas.
        private readonly List<GameObject> _standIns = new List<GameObject>();

        private string _dragField;
        private float _dragStartMouseY;
        private float _dragStartValue;
        private float _dragValuePerPixel;

        public EnemyPreview(bool withUi)
        {
            _withUi = withUi;
        }

        public void Dispose()
        {
            // Cleanup closes the preview scene, which destroys the enemy instance in it.
            DestroyStandIns();
            _utility?.Cleanup();
            _utility = null;
            _rig = null;
            _prefab = null;
            _appliedEntry = null;
            _guides.Clear();
        }

        // Live, animated preview for an unfolded enemy. Call it for every GUI event: it draws on Repaint
        // and handles dragging the lines. Returns true when a drag changed one of the entry's heights.
        public bool DrawLive(Rect rect, EnemyRig prefab, SerializedProperty element, bool animate, bool showGuides)
        {
            int controlId = GUIUtility.GetControlID(GuideDragHint, FocusType.Passive, rect);
            bool changed = showGuides && HandleDrag(rect, element, controlId);

            if (Event.current.type == EventType.Repaint)
                Paint(rect, prefab, (EnemiesData.EnemyEntry)element.boxedValue, animate, showGuides, controlId);

            return changed;
        }

        // Small still picture of just the character, for list rows. The caller owns the texture.
        public Texture2D RenderThumbnail(EnemyRig prefab, EnemiesData.EnemyEntry entry, int size)
        {
            if (!Prepare(prefab, entry))
                return null;

            _utility.BeginStaticPreview(new Rect(0f, 0f, size, size));
            Frame(_utility.camera, _characterBounds, 1f, 1.08f);
            _utility.camera.Render();
            return _utility.EndStaticPreview();
        }

        // ---------- Drawing ----------

        private void Paint(Rect rect, EnemyRig prefab, EnemiesData.EnemyEntry entry, bool animate, bool showGuides, int controlId)
        {
            if (rect.width < 2f || rect.height < 2f)
                return;

            if (!Prepare(prefab, entry))
            {
                EditorGUI.DrawRect(rect, Background);
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            float deltaTime = _lastDrawTime > 0d ? Mathf.Min((float)(now - _lastDrawTime), 0.1f) : 0f;
            _lastDrawTime = now;
            Tick(animate ? deltaTime : 0f);

            CollectGuides();
            if (!_frameFrozen)
            {
                _frame = _characterBounds;
                foreach (Guide guide in _guides)
                    _frame.Encapsulate(guide.World);
            }

            Camera camera = _utility.camera;
            _utility.BeginPreview(rect, GUIStyle.none);
            Frame(camera, _frame, rect.width / rect.height, 1.15f);
            camera.Render();
            Texture texture = _utility.EndPreview();
            GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill, false);

            if (!showGuides)
                return;

            float worldPerPixel = camera.orthographicSize * 2f / rect.height;
            foreach (Guide guide in _guides)
            {
                guide.Box = ToPixels(camera, rect, guide.World);
                guide.LineY = guide.Box.center.y;
                guide.ValuePerPixel = guide.Moves != null ? -worldPerPixel / guide.Moves.parent.lossyScale.y : 0f;
            }

            GUI.BeginClip(rect);
            Rect local = new Rect(0f, 0f, rect.width, rect.height);
            string hovered = GUIUtility.hotControl == 0 && rect.Contains(Event.current.mousePosition)
                ? GuideAt(Event.current.mousePosition.y - rect.y)?.Field
                : null;

            foreach (Guide guide in _guides)
            {
                bool hot = guide.Field != null && (guide.Field == _dragField || guide.Field == hovered);
                DrawGuide(local, guide, hot);
            }

            _hintLabel ??= new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = new Color(1f, 1f, 1f, 0.45f) } };
            GUI.Label(new Rect(6f, local.height - 16f, local.width - 12f, 14f),
                _dragField != null ? "Esc to cancel" : "Drag a line to move that part", _hintLabel);
            GUI.EndClip();

            if (_dragField != null)
            {
                EditorGUIUtility.AddCursorRect(rect, MouseCursor.ResizeVertical, controlId);
            }
            else
            {
                foreach (Guide guide in _guides)
                {
                    if (guide.Field != null)
                        EditorGUIUtility.AddCursorRect(GrabArea(rect, guide), MouseCursor.ResizeVertical);
                }
            }
        }

        private static void DrawGuide(Rect local, Guide guide, bool hot)
        {
            Color lineColor = guide.Color;
            lineColor.a *= hot ? 1f : 0.6f;
            float thickness = hot ? 2f : 1f;
            float y = Mathf.Round(guide.LineY);

            EditorGUI.DrawRect(new Rect(0f, y - (thickness > 1f ? 1f : 0f), local.width, thickness), lineColor);

            // Outline what the line belongs to, so it's clear which part of the enemy it moves.
            if (guide.Field != null && guide.Box.width > 1f && guide.Box.height > 1f)
            {
                Color boxColor = guide.Color;
                boxColor.a *= hot ? 0.9f : 0.45f;
                Rect box = guide.Box;
                EditorGUI.DrawRect(new Rect(box.x, box.y, box.width, 1f), boxColor);
                EditorGUI.DrawRect(new Rect(box.x, box.yMax - 1f, box.width, 1f), boxColor);
                EditorGUI.DrawRect(new Rect(box.x, box.y, 1f, box.height), boxColor);
                EditorGUI.DrawRect(new Rect(box.xMax - 1f, box.y, 1f, box.height), boxColor);
            }

            _guideLabel ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.LowerRight };
            _guideLabel.normal.textColor = guide.Color;
            _guideLabel.fontStyle = hot ? FontStyle.Bold : FontStyle.Normal;
            GUI.Label(new Rect(4f, y - 15f, local.width - 8f, 14f), guide.Label, _guideLabel);
        }

        // Where each line goes: through the middle of what's really drawn for that part.
        private void CollectGuides()
        {
            _guides.Clear();
            if (_withUi)
            {
                // Neutrals and enemies without a brain never plan, so the game hides their bubble (see EnemyRig.Apply).
                AddGuide(_rig.Intent.gameObject.activeSelf ? "Intent bubble" : "Intent bubble (hidden in game: no brain)",
                    IntentColor, "intentHeight", _rig.Intent);
                // The base prefab squashes the status icon row flat, so enemies never show it. Say so,
                // rather than leave a line with nothing on it.
                Vector3 statusScale = _rig.StatusIcons.lossyScale;
                bool statusesHidden = Mathf.Approximately(statusScale.x, 0f) || Mathf.Approximately(statusScale.y, 0f);
                AddGuide(statusesHidden ? "Status icons (hidden in game: row is scaled to 0)" : "Status icons",
                    StatusIconsColor, "statusIconsHeight", _rig.StatusIcons);
                AddGuide("Health bar", HealthBarColor, "healthBarHeight", _rig.HealthBar);
            }

            _guides.Add(new Guide
            {
                Label = "Hex centre",
                Color = HexCentreColor,
                World = new Bounds(_rig.transform.position, Vector3.zero)
            });
        }

        private void AddGuide(string label, Color color, string field, Transform part)
        {
            if (part == null)
                return;

            // With nothing to measure, fall back to a small box where the part's origin is.
            if (!TryMeasure(part, out Bounds world))
                world = new Bounds(part.position, Vector3.one * 0.1f);

            _guides.Add(new Guide { Label = label, Color = color, Field = field, Moves = part, World = world });
        }

        // ---------- Dragging ----------

        private bool HandleDrag(Rect rect, SerializedProperty element, int controlId)
        {
            Event current = Event.current;
            switch (current.GetTypeForControl(controlId))
            {
                case EventType.MouseDown:
                {
                    if (current.button != 0 || !rect.Contains(current.mousePosition))
                        return false;

                    Guide guide = GuideAt(current.mousePosition.y - rect.y);
                    SerializedProperty property = guide != null ? element.FindPropertyRelative(guide.Field) : null;
                    if (property == null)
                        return false;

                    _dragField = guide.Field;
                    _dragStartMouseY = current.mousePosition.y;
                    _dragStartValue = property.floatValue;
                    _dragValuePerPixel = guide.ValuePerPixel;
                    _frameFrozen = true;
                    GUIUtility.hotControl = controlId;
                    current.Use();
                    return false;
                }

                case EventType.MouseDrag:
                {
                    if (GUIUtility.hotControl != controlId || _dragField == null)
                        return false;

                    float value = _dragStartValue + (current.mousePosition.y - _dragStartMouseY) * _dragValuePerPixel;
                    current.Use();
                    return SetDragged(element, Mathf.Round(value * 1000f) / 1000f);
                }

                case EventType.KeyDown:
                {
                    if (GUIUtility.hotControl != controlId || current.keyCode != KeyCode.Escape)
                        return false;

                    bool changed = SetDragged(element, _dragStartValue);
                    EndDrag();
                    current.Use();
                    return changed;
                }

                case EventType.MouseUp:
                {
                    if (GUIUtility.hotControl != controlId)
                        return false;

                    EndDrag();
                    current.Use();
                    return true;
                }
            }

            return false;
        }

        private bool SetDragged(SerializedProperty element, float value)
        {
            SerializedProperty property = element.FindPropertyRelative(_dragField);
            if (property == null || Mathf.Approximately(property.floatValue, value))
                return false;

            property.floatValue = value;
            return true;
        }

        private void EndDrag()
        {
            GUIUtility.hotControl = 0;
            _dragField = null;
            _frameFrozen = false;
        }

        // The movable line nearest the mouse, if it's close enough to grab, else the part it's over.
        private Guide GuideAt(float localY)
        {
            Guide nearest = null;
            float nearestDistance = GrabDistance;
            foreach (Guide guide in _guides)
            {
                if (guide.Field == null)
                    continue;

                float distance = Mathf.Abs(guide.LineY - localY);
                if (distance <= nearestDistance)
                {
                    nearest = guide;
                    nearestDistance = distance;
                }
            }

            return nearest;
        }

        private static Rect GrabArea(Rect rect, Guide guide)
        {
            return new Rect(rect.x, rect.y + guide.LineY - GrabDistance, rect.width, GrabDistance * 2f);
        }

        // ---------- Building the enemy ----------

        // Makes sure the preview instance shows this entry, rebuilding it only when the entry changed.
        private bool Prepare(EnemyRig prefab, EnemiesData.EnemyEntry entry)
        {
            if (prefab == null || entry == null)
                return false;

            if (_utility == null)
            {
                _utility = new PreviewRenderUtility();
                Camera camera = _utility.camera;
                camera.orthographic = true;
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = 100f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Background;
                camera.cullingMask = ~0;
                camera.transform.rotation = Quaternion.identity;
            }

            if (_rig == null || _prefab != prefab)
            {
                if (_rig != null)
                    UnityEngine.Object.DestroyImmediate(_rig.gameObject);

                GameObject instance = _utility.InstantiatePrefabInScene(prefab.gameObject);
                instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                _rig = instance.GetComponent<EnemyRig>();
                _prefab = prefab;
                _appliedEntry = null;
                if (_rig == null)
                    return false;
            }

            string entryJson = JsonUtility.ToJson(entry);
            if (entryJson == _appliedEntry)
                return true;

            // Dragging a line only changes a height, so just move that part instead of rebuilding the
            // character, which would restart its animation on every step of the drag.
            if (_appliedEntry != null && OnlyUiMoved(_appliedEntry, entry, entryJson))
            {
                _appliedEntry = entryJson;
                _rig.ApplyUiPlacement(entry);
                return true;
            }

            _appliedEntry = entryJson;
            _rig.Apply(entry);
            HideEverythingElse();
            if (_withUi)
                ShowUiAsInGame(entry);
            Tick(0f);
            _characterBounds = MeasureCharacter();
            return true;
        }

        private static bool OnlyUiMoved(string appliedJson, EnemiesData.EnemyEntry entry, string entryJson)
        {
            EnemiesData.EnemyEntry applied = JsonUtility.FromJson<EnemiesData.EnemyEntry>(appliedJson);
            applied.healthBarHeight = entry.healthBarHeight;
            applied.statusIconsHeight = entry.statusIconsHeight;
            applied.intentHeight = entry.intentHeight;
            return JsonUtility.ToJson(applied) == entryJson;
        }

        // Turns off every renderer except the character and, for the live preview, the health bar, status
        // icons and intent bubble: hover outlines, markers, info panels and so on. Canvases all go off, as
        // the preview camera can't draw them; the intent bubble gets a stand-in instead.
        private void HideEverythingElse()
        {
            foreach (Renderer renderer in _rig.GetComponentsInChildren<Renderer>(true))
            {
                Transform part = renderer.transform;
                bool shown = part.IsChildOf(_rig.Display) ||
                             (_withUi && (part.IsChildOf(_rig.HealthBar) || part.IsChildOf(_rig.StatusIcons) ||
                                          part.IsChildOf(_rig.Intent)));
                if (!shown)
                    renderer.enabled = false;
            }

            foreach (Canvas canvas in _rig.GetComponentsInChildren<Canvas>(true))
                canvas.enabled = false;
        }

        // Fills the health bar the way the game does at full health, with no shield, and shows the
        // prefab's example intent bubble where it rests when the enemy isn't hovered.
        private void ShowUiAsInGame(EnemiesData.EnemyEntry entry)
        {
            HealthBarManager healthBar = _rig.HealthBar.GetComponent<HealthBarManager>();
            if (healthBar != null)
            {
                healthBar.SetValues(entry.maxHealth, entry.maxHealth, 0f);
                // The game eases the shield away over time; the preview has no time, so hide it now.
                if (healthBar.shieldParentScale != null)
                    healthBar.shieldParentScale.transform.localScale = new Vector3(0f, 0f, 1f);
            }

            foreach (TMP_Text text in _rig.GetComponentsInChildren<TMP_Text>(false))
                text.ForceMeshUpdate();

            RebuildLayouts(_rig.StatusIcons);
            RebuildLayouts(_rig.Intent);
            _rig.Entity.SnapIntentToRest();
            BuildIntentStandIn();
        }

        // ---------- Intent bubble stand-in ----------

        // The game draws the intent bubble on a UI canvas, which Unity's preview camera doesn't render, so
        // the preview lays a copy made of a sprite and 3D text exactly over it, at the canvas's draw order.
        private void BuildIntentStandIn()
        {
            DestroyStandIns();

            Canvas canvas = _rig.Intent.GetComponentInChildren<Canvas>(true);
            int layer = canvas != null ? canvas.sortingLayerID : 0;
            int order = canvas != null ? canvas.sortingOrder : 0;

            // Children come back in drawing order, so each copy goes one step in front of the last.
            foreach (Graphic graphic in _rig.Intent.GetComponentsInChildren<Graphic>(false))
            {
                if (!graphic.enabled)
                    continue;

                if (graphic is Image image && image.sprite != null)
                    _standIns.Add(CopyImage(image, layer, order++));
                else if (graphic is TextMeshProUGUI text)
                    _standIns.Add(CopyText(text, layer, order++));
            }
        }

        private GameObject CopyImage(Image image, int layer, int order)
        {
            GameObject copy = CreateStandIn(image.name + " (preview)", image.transform);
            Rect rect = image.rectTransform.rect;
            SpriteRenderer spriteRenderer = copy.AddComponent<SpriteRenderer>();
            spriteRenderer.sprite = image.sprite;
            spriteRenderer.color = image.color;
            spriteRenderer.sortingLayerID = layer;
            spriteRenderer.sortingOrder = order;

            bool sliced = (image.type == Image.Type.Sliced || image.type == Image.Type.Tiled) && image.hasBorder;
            if (sliced)
            {
                // UI sizes a sliced sprite's corners by the canvas's pixels per unit, so scale the copy to match.
                float scale = image.sprite.pixelsPerUnit / Mathf.Max(0.0001f, image.pixelsPerUnit * image.pixelsPerUnitMultiplier);
                Vector2 size = rect.size / scale;
                spriteRenderer.drawMode = SpriteDrawMode.Sliced;
                spriteRenderer.size = size;
                copy.transform.localScale = new Vector3(scale, scale, 1f);

                // A sliced sprite is drawn around its own pivot, which needn't be its middle (the bubble's is
                // on its left edge), so shift the copy until it covers the image's rect.
                Rect spriteRect = image.sprite.rect;
                Vector2 pivot = new Vector2(image.sprite.pivot.x / spriteRect.width, image.sprite.pivot.y / spriteRect.height);
                copy.transform.localPosition = rect.center - Vector2.Scale(size, new Vector2(0.5f, 0.5f) - pivot) * scale;
            }
            else
            {
                Bounds spriteBounds = image.sprite.bounds;
                Vector3 scale = new Vector3(rect.width / Mathf.Max(0.0001f, spriteBounds.size.x),
                    rect.height / Mathf.Max(0.0001f, spriteBounds.size.y), 1f);
                copy.transform.localScale = scale;
                copy.transform.localPosition = rect.center - (Vector2)Vector3.Scale(spriteBounds.center, scale);
            }

            return copy;
        }

        private GameObject CopyText(TextMeshProUGUI text, int layer, int order)
        {
            GameObject copy = CreateStandIn(text.name + " (preview)", text.transform);
            TextMeshPro mesh = copy.AddComponent<TextMeshPro>();

            // Same box as the UI text.
            RectTransform rect = (RectTransform)copy.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = text.rectTransform.pivot;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;

            // UI text sizes its font in canvas units; this makes 3D text do the same.
            mesh.isOrthographic = true;
            mesh.font = text.font;
            mesh.fontSharedMaterial = text.fontSharedMaterial;
            mesh.spriteAsset = text.spriteAsset;
            mesh.enableAutoSizing = text.enableAutoSizing;
            mesh.fontSizeMin = text.fontSizeMin;
            mesh.fontSizeMax = text.fontSizeMax;
            mesh.fontSize = text.fontSize;
            mesh.fontStyle = text.fontStyle;
            mesh.alignment = text.alignment;
            mesh.textWrappingMode = text.textWrappingMode;
            mesh.overflowMode = text.overflowMode;
            mesh.margin = text.margin;
            mesh.characterSpacing = text.characterSpacing;
            mesh.wordSpacing = text.wordSpacing;
            mesh.lineSpacing = text.lineSpacing;
            mesh.richText = text.richText;
            mesh.color = text.color;
            mesh.sortingLayerID = layer;
            mesh.sortingOrder = order;
            mesh.text = text.text;
            mesh.ForceMeshUpdate();
            return copy;
        }

        // Made hidden and never saved, so building one can't touch the scene you have open.
        private static GameObject CreateStandIn(string name, Transform parent)
        {
            GameObject standIn = EditorUtility.CreateGameObjectWithHideFlags(name, HideFlags.HideAndDontSave);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(standIn, parent.gameObject.scene);
            standIn.transform.SetParent(parent, false);
            standIn.layer = parent.gameObject.layer;
            return standIn;
        }

        private void DestroyStandIns()
        {
            foreach (GameObject standIn in _standIns)
            {
                if (standIn != null)
                    UnityEngine.Object.DestroyImmediate(standIn);
            }

            _standIns.Clear();
        }

        // Lays out the status icon grid and sizes the intent bubble to its text, as the game does each frame.
        // Deepest first, so a bubble fits its text before anything around it is laid out.
        private static void RebuildLayouts(Transform part)
        {
            List<RectTransform> laidOut = new List<RectTransform>();
            foreach (ILayoutController controller in part.GetComponentsInChildren<ILayoutController>(false))
            {
                if (controller is Component component && component.transform is RectTransform rect && !laidOut.Contains(rect))
                    laidOut.Add(rect);
            }

            laidOut.Sort((a, b) => Depth(b).CompareTo(Depth(a)));
            foreach (RectTransform rect in laidOut)
                LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
        }

        private static int Depth(Transform transform)
        {
            int depth = 0;
            for (Transform parent = transform.parent; parent != null; parent = parent.parent)
                depth++;
            return depth;
        }

        // Spine only animates in edit mode when it's told to, so advance it and rebuild its mesh by hand.
        private void Tick(float deltaTime)
        {
            if (_rig.Character == null || !_rig.Character.gameObject.activeInHierarchy || !_rig.Character.IsValid)
                return;

            _rig.Character.Update(deltaTime);
            _rig.Character.Renderer.LateUpdate();
        }

        private Bounds MeasureCharacter()
        {
            // Nothing to show: frame a small area around where the character would be.
            if (!TryMeasure(_rig.Display, out Bounds bounds))
                bounds = new Bounds(_rig.Display.position, new Vector3(0.5f, 0.5f, 0.5f));
            return bounds;
        }

        // The world-space box around everything visible under a part: its renderers and its UI graphics.
        private static bool TryMeasure(Transform part, out Bounds bounds)
        {
            bool found = false;
            bounds = default;

            foreach (Renderer renderer in part.GetComponentsInChildren<Renderer>(false))
            {
                Bounds rendererBounds = renderer.bounds;
                if (!renderer.enabled || (rendererBounds.size.x <= 0f && rendererBounds.size.y <= 0f))
                    continue;
                Include(ref bounds, ref found, rendererBounds);
            }

            Vector3[] corners = new Vector3[4];
            foreach (Graphic graphic in part.GetComponentsInChildren<Graphic>(false))
            {
                if (!graphic.enabled || graphic.canvas == null || !graphic.canvas.enabled)
                    continue;

                graphic.rectTransform.GetWorldCorners(corners);
                Bounds graphicBounds = new Bounds(corners[0], Vector3.zero);
                for (int i = 1; i < corners.Length; i++)
                    graphicBounds.Encapsulate(corners[i]);
                if (graphicBounds.size.x <= 0f && graphicBounds.size.y <= 0f)
                    continue;
                Include(ref bounds, ref found, graphicBounds);
            }

            return found;
        }

        private static void Include(ref Bounds bounds, ref bool found, Bounds more)
        {
            if (found)
            {
                bounds.Encapsulate(more);
            }
            else
            {
                bounds = more;
                found = true;
            }
        }

        // ---------- Camera ----------

        private static void Frame(Camera camera, Bounds bounds, float aspect, float padding)
        {
            camera.aspect = aspect;
            camera.transform.position = new Vector3(bounds.center.x, bounds.center.y, bounds.min.z - 10f);
            float halfHeight = Mathf.Max(bounds.extents.y, bounds.extents.x / Mathf.Max(0.01f, aspect));
            camera.orthographicSize = Mathf.Max(0.05f, halfHeight * padding);
        }

        // A world box as a rect in the preview, measured from the preview's top-left corner.
        private static Rect ToPixels(Camera camera, Rect rect, Bounds world)
        {
            Vector3 min = camera.WorldToViewportPoint(world.min);
            Vector3 max = camera.WorldToViewportPoint(world.max);
            float xMin = Mathf.Min(min.x, max.x) * rect.width;
            float xMax = Mathf.Max(min.x, max.x) * rect.width;
            float yTop = (1f - Mathf.Max(min.y, max.y)) * rect.height;
            float yBottom = (1f - Mathf.Min(min.y, max.y)) * rect.height;
            return Rect.MinMaxRect(xMin, yTop, xMax, yBottom);
        }
    }

    // Still pictures of enemy characters, rendered once per Spine character or sprite and kept until
    // disposed. Framing fits the character, so changing an entry's offset or scale doesn't change its picture.
    internal sealed class EnemyThumbnails : IDisposable
    {
        private readonly int _pixels;
        private readonly Dictionary<string, Texture2D> _cache = new Dictionary<string, Texture2D>();
        private EnemyPreview _renderer;

        public EnemyThumbnails(int pixels)
        {
            _pixels = pixels;
        }

        // The entry's character, or null when it has no look, there's no base prefab, or the game is running.
        public Texture2D Get(EnemyRig prefab, EnemiesData.EnemyEntry entry)
        {
            if (entry == null)
                return null;

            UnityEngine.Object look = entry.skeleton != null ? (UnityEngine.Object)entry.skeleton : entry.sprite;
            return Get(prefab, look, () => entry);
        }

        // Same, for an entry in a SerializedObject. Only reads the whole entry when it needs rendering.
        public Texture2D Get(EnemyRig prefab, SerializedProperty element)
        {
            UnityEngine.Object look = element.FindPropertyRelative("skeleton").objectReferenceValue;
            if (look == null)
                look = element.FindPropertyRelative("sprite").objectReferenceValue;
            return Get(prefab, look, () => (EnemiesData.EnemyEntry)element.boxedValue);
        }

        private Texture2D Get(EnemyRig prefab, UnityEngine.Object look, Func<EnemiesData.EnemyEntry> entry)
        {
            if (look == null || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(look, out string guid, out long localId))
                return null;

            string key = guid + "/" + localId;
            if (_cache.TryGetValue(key, out Texture2D thumbnail))
                return thumbnail;

            if (prefab == null || EditorApplication.isPlayingOrWillChangePlaymode)
                return null;

            _renderer ??= new EnemyPreview(withUi: false);
            thumbnail = _renderer.RenderThumbnail(prefab, entry(), _pixels);
            _cache[key] = thumbnail;
            return thumbnail;
        }

        public void Dispose()
        {
            _renderer?.Dispose();
            _renderer = null;

            foreach (Texture2D thumbnail in _cache.Values)
            {
                if (thumbnail != null)
                    UnityEngine.Object.DestroyImmediate(thumbnail);
            }

            _cache.Clear();
        }
    }
}
