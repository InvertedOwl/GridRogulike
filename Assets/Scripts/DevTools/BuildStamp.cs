using UnityEngine;

namespace DevTools
{
    /// <summary>
    /// Shows the version and whether this is the editor or a build (and when it was built) in the
    /// bottom-left corner, in the editor and development builds only. Development builds also show
    /// DO NOT DISTRIBUTE in the top-left corner.
    /// </summary>
    public sealed class BuildStamp : MonoBehaviour
    {
        private const float Margin = 6f;

        private static BuildStamp _instance;

        private readonly GUIContent _warning = new GUIContent("DO NOT DISTRIBUTE");
        private GUIContent _text;
        private GUIStyle _style;
        private GUIStyle _shadowStyle;
        private GUIStyle _warningStyle;
        private GUIStyle _warningShadowStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (!Debug.isDebugBuild || _instance != null)
                return;

            GameObject stampObject = new GameObject("BuildStamp");
            DontDestroyOnLoad(stampObject);
            _instance = stampObject.AddComponent<BuildStamp>();
        }

        private void Start()
        {
            _text = new GUIContent(BuildInfo.Describe());
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || _text == null)
                return;

            EnsureStyles();
            float scale = Mathf.Max(1f, Screen.height / 1080f);
            Matrix4x4 previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            if (!Application.isEditor)
            {
                Vector2 warningSize = _warningStyle.CalcSize(_warning);
                DrawWithShadow(new Rect(Margin, Margin, warningSize.x, warningSize.y), _warning, _warningStyle, _warningShadowStyle);
            }

            Vector2 size = _style.CalcSize(_text);
            DrawWithShadow(new Rect(Margin, Screen.height / scale - Margin - size.y, size.x, size.y), _text, _style, _shadowStyle);

            GUI.matrix = previousMatrix;
        }

        // Drawn in the normal state on purpose: a label under the cursor would otherwise switch to its
        // hover colors, which turned the shadow into a second, offset copy of the text.
        private static void DrawWithShadow(Rect rect, GUIContent content, GUIStyle style, GUIStyle shadowStyle)
        {
            shadowStyle.Draw(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), content, false, false, false, false);
            style.Draw(rect, content, false, false, false, false);
        }

        private void EnsureStyles()
        {
            if (_style != null)
                return;

            _style = MakeStyle(13, FontStyle.Normal, new Color(1f, 1f, 1f, 0.6f));
            _shadowStyle = MakeStyle(13, FontStyle.Normal, new Color(0f, 0f, 0f, 0.6f));
            _warningStyle = MakeStyle(16, FontStyle.Bold, new Color(1f, 0.32f, 0.3f, 0.8f));
            _warningShadowStyle = MakeStyle(16, FontStyle.Bold, new Color(0f, 0f, 0f, 0.7f));
        }

        private static GUIStyle MakeStyle(int fontSize, FontStyle fontStyle, Color color)
        {
            GUIStyle style = new GUIStyle(GUI.skin.label)
            {
                fontSize = fontSize,
                fontStyle = fontStyle,
                wordWrap = false,
                padding = new RectOffset(0, 0, 0, 0)
            };
            style.normal.textColor = color;
            return style;
        }
    }
}
