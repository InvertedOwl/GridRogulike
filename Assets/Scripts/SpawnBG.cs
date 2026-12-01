using System.Collections;
using System.Collections.Generic;
using Grid;
using UnityEditor;
using UnityEngine;

public class SpawnBG : MonoBehaviour
{
    public GameObject hexPrefab;

    [SerializeField] private int startX = -10;
    [SerializeField] private int startY = -10;
    [SerializeField] private int widthX = 20;
    [SerializeField] private int widthY = 20;

    public List<Color> grasslandColors = new List<Color>();

    public List<Color> currentColors = new List<Color>();

    // Background colors from the current fight's board map. While set they win over
    // environment passive colors and the default grassland colors.
    private readonly List<Color> _boardColors = new List<Color>();
    public bool HasBoardColors => _boardColors.Count > 0;

    public static SpawnBG instance;
    public bool IsColorAnimationRunning => _activeColorAnimations > 0;
    private int _activeColorAnimations;

    // Fallback wait if a tile has no EaseScale to report its own duration.
    [SerializeField] private float flipAnimDuration = 0.2f;
    [Tooltip("Seconds the color wave takes to cross one hex at the center, where it's slowest.")]
    [SerializeField] private float radialRingPause = 0.04f;
    [Tooltip("The color wave speeds up as it spreads: its speed doubles every this many hexes. 0 keeps a constant speed.")]
    [SerializeField, Min(0f)] private float radialSpeedDoublingDistance = 5f;
    [SerializeField] private float colorChangeDelay = 0.1f;
    [SerializeField] private Vector2Int radialCenterOffset = Vector2Int.zero;
    [SerializeField] private float tileOrthogonalSeparation = 0.001f;

    public void Awake ()
    {
        instance = this;
    }

    // This class is allowed to use UnityEngine.Random because the BG colors
    // are non-consequential and probably shouldn't be seeded anyway.
    void Start()
    {
        DestroyBackground();
        SpawnBackground();
    }

    private void DestroyBackground()
    {
        foreach (Transform hex in transform)
        {
            DestroyImmediate(hex.gameObject);
        }
    }

    private void SpawnBackground()
    {
        for (int y = startY; y < startY + widthY; y++)
        {
            for (int x = startX; x < startX + widthX; x++)
            {
                GameObject hex = Instantiate(hexPrefab, transform);
                hex.transform.localPosition = HexGridManager.GetHexCenterWithOrthogonalOffset(
                    x,
                    y,
                    tileOrthogonalSeparation);

                BGTile bgTile = hex.GetComponent<BGTile>();
                bgTile.SetGridCoords(new Vector2Int(x, y));
                bgTile.SetColor(
                    RandomizeColor(grasslandColors[Random.Range(0, grasslandColors.Count)])
                );
            }
        }
    }

    public void RefreshDecorations()
    {
        foreach (Transform child in transform)
        {
            BGTile tile = child.GetComponentInChildren<BGTile>();
            if (tile != null)
                tile.SetRandomDecoration();
        }
    }

    public static Color RandomizeColor(Color original, float hueShift = 0.002f, float satShift = 0.02f, float valShift = 0.02f)
    {
        Color.RGBToHSV(original, out float h, out float s, out float v);

        h += Random.Range(-hueShift, hueShift);
        h = (h + 1f) % 1f;

        s = Mathf.Clamp01(s + Random.Range(-satShift, satShift));
        v = Mathf.Clamp01(v + Random.Range(-valShift, valShift));

        return Color.HSVToRGB(h, s, v);
    }

    [ContextMenu("Refresh Grid")]
    public void RefreshGrid()
    {
        DestroyBackground();
        SpawnBackground();
    }

    // Null or empty clears them. Takes effect on the next SetColorAnimation.
    public void SetBoardColors(IEnumerable<Color> colors)
    {
        _boardColors.Clear();
        if (colors != null)
            _boardColors.AddRange(colors);
    }

    public void SetColorAnimation(List<string> decorationNames = null)
    {
        StartCoroutine(ColorAnimationRadial(decorationNames));
    }

    IEnumerator ColorAnimationRadial(List<string> decorationNames)
    {
        _activeColorAnimations++;

        List<Color> colors = new List<Color>();

        if (_boardColors.Count != 0)
        {
            colors.AddRange(_boardColors);
        }
        else if (currentColors.Count != 0)
        {
            colors.AddRange(currentColors);
        }
        else
        {
            colors.AddRange(grasslandColors);
        }
        
        List<RadialTileEntry> tiles = GetTilesByWaveDelay();
        float sharedFlipDuration = GetSharedFlipDuration(tiles);
        HexGridManager.Instance?.AnimateTilesWithBackgroundColors(
            colors,
            GetWaveDelay,
            sharedFlipDuration,
            colorChangeDelay);

        float startTime = Time.time;
        float longestFlipDuration = 0f;

        foreach (RadialTileEntry entry in tiles)
        {
            // Tiles are sorted by delay, so this flips every tile that's due, then waits a frame.
            while (Time.time - startTime < entry.Delay)
                yield return null;

            BGTile tile = entry.Tile;
            if (tile == null)
                continue;

            // Animate to -1 (flip)
            EaseScale ease = tile.EaseScale;
            if (ease != null)
            {
                Transform tileTransform = tile.transform;
                longestFlipDuration = Mathf.Max(longestFlipDuration, ease.durationSeconds);
                ease.SetScale(new Vector3(-1, 1, 1), () => SnapScaleBackToOne(tileTransform));
            }

            StartCoroutine(SetBGColor(tile, colors[Random.Range(0, colors.Count)], decorationNames));
        }

        yield return new WaitForSeconds(Mathf.Max(longestFlipDuration, flipAnimDuration, 0.1f));
        _activeColorAnimations = Mathf.Max(0, _activeColorAnimations - 1);
    }

    private float GetSharedFlipDuration(List<RadialTileEntry> tiles)
    {
        foreach (RadialTileEntry entry in tiles)
        {
            if (entry.Tile?.EaseScale != null)
                return entry.Tile.EaseScale.durationSeconds;
        }

        return flipAnimDuration;
    }

    private List<RadialTileEntry> GetTilesByWaveDelay()
    {
        List<RadialTileEntry> tiles = new List<RadialTileEntry>();
        int count = transform.childCount;

        if (count == 0 || widthX <= 0)
            return tiles;

        for (int i = 0; i < count; i++)
        {
            Transform child = transform.GetChild(i);
            BGTile tile = child.GetComponentInChildren<BGTile>();

            if (tile == null)
                continue;

            tiles.Add(new RadialTileEntry
            {
                Tile = tile,
                Delay = GetWaveDelay(GetCoordsForChildIndex(i)),
                Index = i
            });
        }

        tiles.Sort((a, b) =>
        {
            int delayCompare = a.Delay.CompareTo(b.Delay);
            return delayCompare != 0 ? delayCompare : a.Index.CompareTo(b.Index);
        });

        return tiles;
    }

    // Seconds after the wave starts that the tile at these grid coords flips. Shared with the
    // board tiles so both flip together.
    public float GetWaveDelay(Vector2Int coords)
    {
        // Straight-line distance between hex centers, in hexes (a neighbor is 1), so the wave
        // spreads as a circle instead of the hexagon you get from counting hex steps.
        Vector2Int center = GetBackgroundCenterCoords();
        float distance = Vector2.Distance(
            HexGridManager.GetHexCenter(coords.x, coords.y),
            HexGridManager.GetHexCenter(center.x, center.y)) / HexNeighborSpacing;

        float secondsPerHexAtCenter = Mathf.Max(0f, radialRingPause);
        if (radialSpeedDoublingDistance <= 0f)
            return secondsPerHexAtCenter * distance;

        // The wave's speed grows as e^(k*d), so the time to reach distance d is the integral of
        // e^(-k*s) from 0 to d: (1 - e^(-k*d)) / k.
        float k = Mathf.Log(2f) / radialSpeedDoublingDistance;
        return secondsPerHexAtCenter * (1f - Mathf.Exp(-k * distance)) / k;
    }

    // Distance between neighboring hex centers in GetHexCenter's layout.
    private static readonly float HexNeighborSpacing = Mathf.Sqrt(3f) / 2f;

    private Vector2Int GetBackgroundCenterCoords()
    {
        return new Vector2Int(startX + widthX / 2, startY + widthY / 2) + radialCenterOffset;
    }

    private Vector2Int GetCoordsForChildIndex(int index)
    {
        return new Vector2Int(startX + index % widthX, startY + index / widthX);
    }

    private struct RadialTileEntry
    {
        public BGTile Tile;
        public float Delay;
        public int Index;
    }

    private void SnapScaleBackToOne(Transform t)
    {
        if (t == null)
            return;

        // Snap immediately back to normal
        t.localScale = Vector3.one;
    }

    IEnumerator SetBGColor(BGTile tile, Color color, List<string> decorationNames)
    {
        yield return new WaitForSeconds(colorChangeDelay);
        tile.SetColor(RandomizeColor(color), decorationNames);
    }
}

#if UNITY_EDITOR
[CustomEditor(typeof(SpawnBG))]
public class MyButtonExampleEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        SpawnBG myScript = (SpawnBG)target;
        if (GUILayout.Button("Change Color"))
        {
            myScript.SetColorAnimation();
        }
    }
}
#endif
