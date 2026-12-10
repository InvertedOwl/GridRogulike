using System;
using UnityEngine;

namespace Util
{
    // Stretches an arrow sprite (the chevron "Square") from a tail point to a head point every frame.
    // The sprite's +X runs tail -> head and its X scale is set so it spans exactly that distance. It turns
    // around that line to face the camera (an axial billboard), so the chevrons stay readable from any angle.
    // The endpoints are functions so the arrow follows entities and tiles as they move or change height.
    [DefaultExecutionOrder(1000)] // After whatever moves entities and tiles this frame.
    public class SpriteArrowController : MonoBehaviour
    {
        [Tooltip("The stretched sprite. Defaults to the first SpriteRenderer under this object.")]
        public SpriteRenderer body;
        [Tooltip("Camera to face. Defaults to Camera.main.")]
        public Camera viewCamera;
        [Tooltip("World units left empty at the tail end.")]
        public float startPadding;
        [Tooltip("World units left empty at the head end.")]
        public float endPadding;

        private Func<Vector3> _tail;
        private Func<Vector3> _head;
        private Transform _iconContainer;

        public Transform IconContainer
        {
            get
            {
                CacheReferences();
                return _iconContainer;
            }
        }

        public void SetEndpoints(Func<Vector3> tail, Func<Vector3> head)
        {
            _tail = tail;
            _head = head;
            Refresh();
        }

        private void LateUpdate()
        {
            Refresh();
        }

        public void Refresh()
        {
            if (_tail == null || _head == null)
                return;

            CacheReferences();
            if (body == null || body.sprite == null)
                return;

            Vector3 tail = _tail();
            Vector3 toHead = _head() - tail;
            float distance = toHead.magnitude;
            float length = distance - startPadding - endPadding;
            body.enabled = length > 1e-4f;
            if (!body.enabled)
                return;

            Vector3 direction = toHead / distance;
            Vector3 start = tail + direction * startPadding;
            Vector3 end = start + direction * length;

            transform.SetPositionAndRotation(start, FacingRotation(direction, (start + end) * 0.5f));

            // Stretch along local X. Sprite bounds are in the sprite's own units, so any sprite size or pivot
            // works; the body is centred on the tail -> head line (its authored X/Y position is replaced).
            float rootScaleX = Mathf.Abs(transform.lossyScale.x) > 1e-4f ? transform.lossyScale.x : 1f;
            float localLength = length / rootScaleX;
            Bounds spriteBounds = body.sprite.bounds;
            Transform bodyTransform = body.transform;

            Vector3 scale = bodyTransform.localScale;
            scale.x = localLength / Mathf.Max(spriteBounds.size.x, 1e-4f);
            bodyTransform.localScale = scale;
            bodyTransform.localRotation = Quaternion.identity;
            bodyTransform.localPosition = new Vector3(
                localLength * 0.5f - spriteBounds.center.x * scale.x,
                -spriteBounds.center.y * scale.y,
                0f);

            if (_iconContainer != null)
                _iconContainer.position = end;
        }

        // +X along the arrow, rolled about it so the sprite's face points as much at the camera as it can.
        private Quaternion FacingRotation(Vector3 direction, Vector3 centre)
        {
            if (viewCamera == null)
                viewCamera = Camera.main;

            Vector3 toCamera = viewCamera == null ? Vector3.back
                : viewCamera.orthographic ? -viewCamera.transform.forward
                : viewCamera.transform.position - centre;

            Vector3 normal = Vector3.ProjectOnPlane(toCamera, direction);
            if (normal.sqrMagnitude < 1e-8f) // Looking straight down the arrow: lie flat on the board instead.
                normal = Vector3.ProjectOnPlane(Vector3.back, direction);
            if (normal.sqrMagnitude < 1e-8f)
                normal = Vector3.ProjectOnPlane(Vector3.up, direction);

            // Sprites show their face toward -Z. With right = direction, up = forward x right.
            Vector3 forward = -normal.normalized;
            return Quaternion.LookRotation(forward, Vector3.Cross(forward, direction));
        }

        private void CacheReferences()
        {
            if (body == null)
                body = GetComponentInChildren<SpriteRenderer>(true);

            if (_iconContainer == null)
                _iconContainer = transform.Find("IconList");
        }
    }
}
