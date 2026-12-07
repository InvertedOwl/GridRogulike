using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DevTools
{
    /// <summary>
    /// In-game developer console, in the editor and development builds only. Press Enter to open it and
    /// Escape to close it. Tab takes the highlighted suggestion, Up/Down move through suggestions (or past
    /// commands when the line is empty), Enter runs the line (or takes the suggestion you arrowed onto).
    /// Commands are static methods marked [DevCommand]; see GameDevCommands.
    /// </summary>
    // Runs before the UI EventSystem (order 0) so Enter can clear the UI selection before the
    // EventSystem sends it a Submit, which would press the last button you clicked.
    [DefaultExecutionOrder(-10000)]
    public sealed class DevConsole : MonoBehaviour
    {
        private const string InputControlName = "DevConsoleInput";
        private const int MaxOutputLines = 200;
        private const int VisibleOutputLines = 12;
        private const float LineHeight = 22f;
        private const float InputHeight = 30f;
        private const float Padding = 8f;

        /// <summary>True while the console is open.</summary>
        public static bool IsOpen { get; private set; }

        /// <summary>
        /// Game keyboard shortcuts should do nothing while this is true: the console is open, or it was
        /// just closed, so the Escape that closed it doesn't also pause the game or close a menu.
        /// </summary>
        public static bool BlocksGameKeys => IsOpen || Time.frameCount - _closedFrame <= 1;

        private static DevConsole _instance;
        private static int _closedFrame = -10;

        private readonly List<string> _output = new List<string>();
        private readonly List<string> _history = new List<string>();
        private List<DevSuggestion> _suggestions = new List<DevSuggestion>();
        private string _input = "";
        private int _historyIndex = -1;
        private int _selected;
        private bool _browsingSuggestions; // Moved through suggestions with the arrow keys since the last edit.
        private int _replaceStart;
        private bool _moveCursorToEnd;
        private bool _swallowEnter; // The Enter that opened the console is still held down.

        private GUIStyle _lineStyle;
        private GUIStyle _hintStyle;
        private GUIStyle _inputStyle;
        private Texture2D _background;
        private Texture2D _highlight;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            IsOpen = false;
            _instance = null;
            _closedFrame = -10;

            // Unity's own development console pops up over the game whenever something logs an error.
            // It starts off; the unityconsole command turns it back on.
            if (Debug.isDebugBuild)
                Debug.developerConsoleEnabled = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (!Debug.isDebugBuild || _instance != null)
                return;

            GameObject consoleObject = new GameObject("DevConsole");
            DontDestroyOnLoad(consoleObject);
            _instance = consoleObject.AddComponent<DevConsole>();
        }

        public static void Print(string line)
        {
            if (_instance == null)
                return;

            _instance._output.Add(line ?? "");
            if (_instance._output.Count > MaxOutputLines)
                _instance._output.RemoveRange(0, _instance._output.Count - MaxOutputLines);
        }

        public static void ClearOutput()
        {
            _instance?._output.Clear();
        }

        private void OnDestroy()
        {
            if (_instance == this)
                IsOpen = false;
        }

        // Opening (and closing, where Input sees the Escape) happens here, before other scripts' Update, so
        // they see the console's state for this frame's key press. Typing, Enter to run, and the rest
        // happen in OnGUI.
        //
        // In builds, Input doesn't report keys while the console's text box has focus
        // (Input.eatKeyPressOnTextFieldFocus), so nothing that happens while the console is open may
        // depend on Input: OnGUI also closes on Escape, and the held-down Enter is tracked there.
        private void Update()
        {
            if (IsOpen)
            {
                // Enter runs commands, so the game's UI mustn't hold a selection the EventSystem would
                // send a Submit to, pressing the last button you clicked.
                ClearUiSelection();
                if (Input.GetKeyDown(KeyCode.Escape))
                    SetOpen(false);
                return;
            }

            bool enter = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
            if (enter && !IsTypingInUi())
            {
                ClearUiSelection();
                SetOpen(true);
                _swallowEnter = true;
            }
        }

        // A focused text box in the game's own UI keeps its Enter.
        private static bool IsTypingInUi()
        {
            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (selected == null)
                return false;

            TMP_InputField tmpField = selected.GetComponent<TMP_InputField>();
            UnityEngine.UI.InputField field = selected.GetComponent<UnityEngine.UI.InputField>();
            return (tmpField != null && tmpField.isFocused) || (field != null && field.isFocused);
        }

        private static void ClearUiSelection()
        {
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null)
                EventSystem.current.SetSelectedGameObject(null);
        }

        private void OnGUI()
        {
            if (!IsOpen)
                return;

            Event current = Event.current;
            bool isEnterKey = current.keyCode == KeyCode.Return || current.keyCode == KeyCode.KeypadEnter;
            if (current.type == EventType.KeyUp && isEnterKey)
                _swallowEnter = false;

            if (current.type == EventType.KeyDown)
            {
                // The Enter that opened the console (and its key repeats) must not also run the empty line.
                if (_swallowEnter && (isEnterKey || current.character == '\n'))
                    current.Use();
                else if (HandleKey(current))
                    current.Use();

                // Escape closed it. Drawing now would hand the text box keyboard focus again.
                if (!IsOpen)
                    return;
            }

            EnsureStyles();
            GUI.depth = -1000;
            float scale = Mathf.Max(1f, Screen.height / 1080f);
            Matrix4x4 previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            Draw(Screen.width / scale);
            GUI.matrix = previousMatrix;
        }

        private bool HandleKey(Event current)
        {
            switch (current.keyCode)
            {
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                    // After arrowing onto a suggestion, Enter takes it (like Tab); otherwise it runs the line.
                    if (_browsingSuggestions && _historyIndex < 0 && _selected < _suggestions.Count)
                        AcceptSuggestion(_selected);
                    else
                        Submit();
                    return true;
                case KeyCode.Escape:
                    // Update closes the console when Input sees the Escape, which builds don't while the
                    // text box has focus; this catches it then. BlocksGameKeys still covers the next frame.
                    SetOpen(false);
                    return true;
                case KeyCode.Tab:
                    AcceptSuggestion(_selected);
                    return true;
                case KeyCode.UpArrow:
                    Navigate(-1);
                    return true;
                case KeyCode.DownArrow:
                    Navigate(1);
                    return true;
            }

            // Tab and Enter also arrive as typed characters.
            return current.character == '\t' || current.character == '\n';
        }

        private void SetOpen(bool open)
        {
            IsOpen = open;
            _historyIndex = -1;
            if (open)
            {
                RefreshSuggestions();
                _moveCursorToEnd = true;
            }
            else
            {
                GUIUtility.keyboardControl = 0;
                _closedFrame = Time.frameCount;
                _swallowEnter = false;
            }
        }

        private void Submit()
        {
            string line = _input.Trim();
            _input = "";
            _historyIndex = -1;
            _suggestions = new List<DevSuggestion>();
            _browsingSuggestions = false;
            _moveCursorToEnd = true;

            if (line.Length == 0)
                return;

            if (_history.Count == 0 || _history[_history.Count - 1] != line)
                _history.Add(line);

            Print("<color=#8a93a6>> " + line.Replace("<", "<​") + "</color>");
            string result = DevCommandRegistry.Execute(line, out bool failed);
            if (!string.IsNullOrEmpty(result))
                Print(failed ? "<color=#ff7a7a>" + result + "</color>" : result);
        }

        private void AcceptSuggestion(int index)
        {
            if (_historyIndex >= 0 || index < 0 || index >= _suggestions.Count)
                return;

            _input = DevCommandRegistry.ApplySuggestion(_input, _replaceStart, _suggestions[index]);
            RefreshSuggestions();
            _moveCursorToEnd = true;
        }

        // Up/Down move through suggestions while typing, and through past commands otherwise.
        private void Navigate(int direction)
        {
            if (_historyIndex < 0 && _suggestions.Count > 0)
            {
                _selected = (_selected + direction + _suggestions.Count) % _suggestions.Count;
                _browsingSuggestions = true;
                return;
            }

            if (_history.Count == 0)
                return;

            if (_historyIndex < 0)
            {
                if (direction > 0)
                    return;
                _historyIndex = _history.Count - 1;
            }
            else
            {
                _historyIndex += direction;
            }

            if (_historyIndex >= _history.Count)
            {
                _historyIndex = -1;
                _input = "";
            }
            else
            {
                _historyIndex = Mathf.Max(0, _historyIndex);
                _input = _history[_historyIndex];
            }

            _suggestions = new List<DevSuggestion>();
            _browsingSuggestions = false;
            _moveCursorToEnd = true;
        }

        private void RefreshSuggestions()
        {
            _suggestions = DevCommandRegistry.GetSuggestions(_input, out _replaceStart);
            _selected = 0;
            _browsingSuggestions = false;
        }

        private void Draw(float width)
        {
            int outputLines = Mathf.Min(VisibleOutputLines, _output.Count);

            // Typing in the text field (or clicking a suggestion) below swaps in a new suggestion list
            // partway through this draw, so draw this frame's rows from the list as it was here.
            List<DevSuggestion> shown = _suggestions;
            int suggestionLines = _historyIndex < 0 ? shown.Count : 0;
            float height = Padding * 2f + outputLines * LineHeight + InputHeight +
                           (suggestionLines > 0 ? 4f + suggestionLines * LineHeight : 0f);
            GUI.DrawTexture(new Rect(0f, 0f, width, height), _background);

            float innerWidth = width - Padding * 2f;
            float y = Padding;
            for (int i = _output.Count - outputLines; i < _output.Count; i++)
            {
                GUI.Label(new Rect(Padding, y, innerWidth, LineHeight), _output[i], _lineStyle);
                y += LineHeight;
            }

            Rect inputRect = new Rect(Padding, y, innerWidth, InputHeight);
            GUI.SetNextControlName(InputControlName);
            string typed = GUI.TextField(inputRect, _input, _inputStyle);
            if (typed != _input)
            {
                _input = typed;
                _historyIndex = -1;
                RefreshSuggestions();
            }

            if (_input.Length == 0)
            {
                GUI.Label(
                    new Rect(inputRect.x + 8f, inputRect.y, inputRect.width - 8f, inputRect.height),
                    "Type help for commands.  Tab completes, Up/Down for history, Esc closes.",
                    _hintStyle);
            }

            KeepInputFocused();
            y += InputHeight + 4f;

            for (int i = 0; i < suggestionLines; i++)
            {
                Rect row = new Rect(Padding, y, innerWidth, LineHeight);
                if (i == _selected)
                    GUI.DrawTexture(row, _highlight);

                DevSuggestion suggestion = shown[i];
                string text = string.IsNullOrEmpty(suggestion.Hint)
                    ? suggestion.Value
                    : suggestion.Value + "    <color=#8a93a6>" + suggestion.Hint + "</color>";
                if (GUI.Button(row, text, _lineStyle))
                {
                    AcceptSuggestion(i);
                    break;
                }

                y += LineHeight;
            }
        }

        private void KeepInputFocused()
        {
            if (GUI.GetNameOfFocusedControl() != InputControlName)
            {
                GUI.FocusControl(InputControlName);
                return;
            }

            if (!_moveCursorToEnd)
                return;

            TextEditor editor = (TextEditor)GUIUtility.GetStateObject(typeof(TextEditor), GUIUtility.keyboardControl);
            editor.text = _input;
            editor.MoveTextEnd();
            _moveCursorToEnd = false;
        }

        private void EnsureStyles()
        {
            if (_lineStyle != null)
                return;

            _background = MakeTexture(new Color(0.06f, 0.07f, 0.09f, 0.93f));
            _highlight = MakeTexture(new Color(0.25f, 0.36f, 0.58f, 0.65f));

            _lineStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                richText = true,
                wordWrap = false,
                clipping = TextClipping.Clip,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(4, 4, 0, 0)
            };
            Color text = new Color(0.9f, 0.92f, 0.95f);
            _lineStyle.normal.textColor = text;
            _lineStyle.hover.textColor = Color.white;
            _lineStyle.active.textColor = Color.white;

            _hintStyle = new GUIStyle(_lineStyle);
            _hintStyle.normal.textColor = new Color(0.55f, 0.58f, 0.65f);

            _inputStyle = new GUIStyle(GUI.skin.textField)
            {
                fontSize = 16,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(8, 8, 4, 4)
            };
        }

        private static Texture2D MakeTexture(Color color)
        {
            Texture2D texture = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }
    }
}
