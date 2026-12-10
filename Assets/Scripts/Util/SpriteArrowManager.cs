using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using System;
using Grid;
using TMPro;
using Util;

public class SpriteArrowManager : MonoBehaviour
{
    public enum ArrowKind
    {
        Attack,
        Move
    }

    public static SpriteArrowManager Instance { get; private set; }

    public Dictionary<string, GameObject> arrows = new Dictionary<string, GameObject>();
    private readonly HashSet<string> enemyPreviewArrows = new HashSet<string>();
    private readonly Dictionary<string, bool> enemyPreviewArrowLocalVisibility = new Dictionary<string, bool>();
    private bool enemyPreviewArrowsVisible = true;

    private static readonly int ZTestId = Shader.PropertyToID("_ZTest");
    // Copies of the arrow prefabs' materials that skip the depth test, one per source material.
    private readonly Dictionary<Material, Material> _overTilesMaterials = new Dictionary<Material, Material>();

    void Awake ()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        foreach (Material copy in _overTilesMaterials.Values)
        {
            if (copy != null)
                Destroy(copy);
        }

        _overTilesMaterials.Clear();
    }

    [Tooltip("Arrow used for attacks (DangerArrow). Its sprite and material define the look.")]
    public GameObject arrowPrefab;
    [Tooltip("Arrow used for moves (MoveArrow). Falls back to the attack arrow when empty.")]
    public GameObject moveArrowPrefab;

    // Arrow from one tile's centre to another's.
    public string CreateArrow(Vector2Int tail, Vector2Int head, ArrowKind kind, string icon = "", int amount = 0, bool enemyPreview = false)
    {
        return CreateArrow(TileCenter(tail), TileCenter(head), kind, icon, amount, enemyPreview);
    }

    // Arrow between two moving world points, re-read every frame (see AbstractEntity.ArrowOrigin and TileCenter).
    public string CreateArrow(Func<Vector3> tail, Func<Vector3> head, ArrowKind kind, string icon = "", int amount = 0, bool enemyPreview = false)
    {
        GameObject prefab = kind == ArrowKind.Move && moveArrowPrefab != null ? moveArrowPrefab : arrowPrefab;
        GameObject arrow = Instantiate(prefab);
        DrawOverTiles(arrow);
        string uuid = Guid.NewGuid().ToString();
        arrows.Add(uuid, arrow);

        if (enemyPreview)
        {
            enemyPreviewArrows.Add(uuid);
            enemyPreviewArrowLocalVisibility[uuid] = false;
        }

        SpriteArrowController controller = arrow.GetComponentInChildren<SpriteArrowController>(true);
        if (controller == null)
            controller = arrow.AddComponent<SpriteArrowController>();
        controller.SetEndpoints(tail, head);

        SetArrowIcon(controller, icon, amount);

        if (enemyPreview)
            arrow.SetActive(enemyPreviewArrowsVisible && enemyPreviewArrowLocalVisibility[uuid]);

        return uuid;
    }

    // Arrows run along the tile tops, so part of them sits inside the tiles' opaque 3D meshes, which write
    // depth and hide them whatever their Order in Layer. Swap in materials that skip the depth test (the
    // arrow shaders' Depth Test property), so arrows draw over the tiles. Transparent sprites, entities
    // included, still sort over them by Order in Layer.
    private void DrawOverTiles(GameObject arrow)
    {
        foreach (Renderer arrowRenderer in arrow.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = arrowRenderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
            {
                Material source = materials[i];
                if (source == null || !source.HasProperty(ZTestId))
                    continue;

                if (!_overTilesMaterials.TryGetValue(source, out Material copy) || copy == null)
                {
                    copy = new Material(source) { name = source.name + " (Over Tiles)" };
                    copy.SetFloat(ZTestId, (float)CompareFunction.Always);
                    _overTilesMaterials[source] = copy;
                }

                materials[i] = copy;
                changed = true;
            }

            if (changed)
                arrowRenderer.sharedMaterials = materials;
        }
    }

    // The centre of a tile's top face, following the tile as it rises or sinks.
    public static Func<Vector3> TileCenter(Vector2Int hex)
    {
        return () => GetTileCenter(hex);
    }

    public static Vector3 GetTileCenter(Vector2Int hex)
    {
        HexGridManager grid = HexGridManager.Instance;
        if (grid == null)
            return Vector3.zero;

        if (grid._hexObjects.TryGetValue(hex, out GameObject tile) && tile != null)
            return tile.transform.position;

        return grid.GetHexWorldPosition(hex);
    }

    // Shows the IconList child named after the icon, if the arrow prefab has one.
    private void SetArrowIcon(SpriteArrowController controller, string icon, int amount)
    {
        Transform iconContainer = controller.IconContainer;
        if (iconContainer == null)
            return;

        foreach (Transform iconTransform in iconContainer)
        {
            bool isTargetIcon = iconTransform.gameObject.name == icon;
            iconTransform.gameObject.SetActive(isTargetIcon);

            if (isTargetIcon)
                SetIconText(iconTransform, amount.ToString());
        }
    }

    private void SetIconText(Transform iconTransform, string text)
    {
        TMP_Text textComponent = iconTransform.GetComponentInChildren<TMP_Text>(true);
        if (textComponent != null)
            textComponent.text = text;
    }

    public void DestroyArrow(string uuid)
    {
        if (string.IsNullOrEmpty(uuid) || !arrows.TryGetValue(uuid, out GameObject arrow))
            return;

        enemyPreviewArrows.Remove(uuid);
        enemyPreviewArrowLocalVisibility.Remove(uuid);
        if (arrow != null)
            Destroy(arrow);
        arrows.Remove(uuid);
    }

    public void SetEnemyPreviewArrowsVisible(bool visible)
    {
        enemyPreviewArrowsVisible = visible;

        foreach (string uuid in enemyPreviewArrows)
        {
            if (arrows.TryGetValue(uuid, out GameObject arrow) && arrow != null)
            {
                bool localVisible = enemyPreviewArrowLocalVisibility.TryGetValue(uuid, out bool value) && value;
                arrow.SetActive(visible && localVisible);
            }
        }
    }

    public void SetEnemyPreviewArrowVisible(string uuid, bool visible)
    {
        if (string.IsNullOrEmpty(uuid) || !enemyPreviewArrows.Contains(uuid))
            return;

        enemyPreviewArrowLocalVisibility[uuid] = visible;

        if (arrows.TryGetValue(uuid, out GameObject arrow) && arrow != null)
            arrow.SetActive(enemyPreviewArrowsVisible && visible);
    }

}
