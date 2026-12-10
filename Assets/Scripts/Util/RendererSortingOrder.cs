using UnityEngine;

namespace Util
{
    // Sets Order in Layer on this object's renderers (MeshRenderers don't show it in the Inspector).
    //
    // Transparent 3D models (e.g. FlatTransparent) are sorted with the board's sprites by Order in Layer
    // before distance. At the default 0 they draw before most tile sprites, so the board can't show
    // through them (it comes out black). 30 puts them after every tile sprite (up to ~21) and before
    // arrows (47) and entities (81-87); FlatTransparent's Hide Inner Faces depth then still hides arrows
    // and entities standing behind the model.
    [ExecuteAlways]
    public class RendererSortingOrder : MonoBehaviour
    {
        [Tooltip("Tile sprites go up to about 21, arrows are 47, entities 81-87.")]
        public int sortingOrder = 30;
        [Tooltip("Also set renderers on child objects.")]
        public bool includeChildren = true;

        private void OnEnable()
        {
            Apply();
        }

        private void OnValidate()
        {
            Apply();
        }

        public void Apply()
        {
            Renderer[] renderers = includeChildren
                ? GetComponentsInChildren<Renderer>(true)
                : GetComponents<Renderer>();

            foreach (Renderer target in renderers)
            {
                target.sortingOrder = sortingOrder;
                WarnIfOpaqueQueue(target);
            }
        }

        // Order in Layer only sorts within the transparent queue. A material in the opaque queue (e.g. one
        // switched over from Lit that kept Render Queue 2000) draws before every sprite regardless.
        private static void WarnIfOpaqueQueue(Renderer target)
        {
            foreach (Material material in target.sharedMaterials)
            {
                if (material != null && material.renderQueue <= 2500 &&
                    material.GetTag("RenderType", false) == "Transparent")
                {
                    Debug.LogWarning(
                        $"'{material.name}' on '{target.name}' is transparent but uses Render Queue {material.renderQueue}, " +
                        "so it draws before the board and shows black behind it. Set its Render Queue to From Shader.",
                        target);
                }
            }
        }
    }
}
