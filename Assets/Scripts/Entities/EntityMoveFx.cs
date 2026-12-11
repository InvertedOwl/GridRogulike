using Grid;
using UnityEngine;

namespace Entities
{
    /// <summary>
    /// The little burst an entity leaves when it moves a tile: it bursts back the way the entity came from, sits
    /// on the hex's face a little behind the entity, and travels with it to its new tile.
    /// </summary>
    public static class EntityMoveFx
    {
        private const string FxKey = "ToonPunchLight";
        private const float Scale = 0.7f;
        // The effect's own playback speed, used in place of the FXManager's so changing that leaves it alone. It
        // still scales with the animation speed setting.
        private const float PlaybackSpeed = 0.8f;
        // How far behind the entity the effect starts, in hexes.
        private const float BackOffsetHexes = 0.25f;

        /// <summary>boardLocalOffset: where the entity stands relative to its hex, so the effect sits on the hex.</summary>
        public static void Play(AbstractEntity entity, Vector2Int from, Vector2Int to, Vector3 boardLocalOffset)
        {
            if (from == to || FXManager.Instance == null)
                return;

            if (!TryGetHexWorldPosition(from, out Vector3 fromPosition) ||
                !TryGetHexWorldPosition(to, out Vector3 toPosition))
            {
                return;
            }

            Vector3 moveDirection = toPosition - fromPosition;
            if (moveDirection.sqrMagnitude <= Mathf.Epsilon)
                return;

            Transform entityTransform = entity.transform;
            // Starts on the entity and is attached to it, so it travels with the entity to its new tile.
            if (!FXManager.Instance.TryPlayAttached(FxKey, entityTransform, entityTransform.position, out GameObject fx) ||
                fx == null)
            {
                return;
            }

            // Lined up with the move as it looks on screen, bursting back the way the entity came from. The board
            // tilts away from the camera, so the move itself points partly into the screen, and up or down moves
            // would show the effect end-on. Its up faces the camera, the way the effect was made.
            Camera mainCamera = Camera.main;
            Vector3 towardCamera = mainCamera != null ? -mainCamera.transform.forward : Vector3.back;
            Vector3 screenDirection = Vector3.ProjectOnPlane(moveDirection, towardCamera);
            if (screenDirection.sqrMagnitude <= Mathf.Epsilon)
                return;

            fx.transform.rotation = Quaternion.LookRotation(-screenDirection.normalized, towardCamera);
            fx.transform.localScale *= Scale;

            // The FXManager already played it at EffectSpeed; swap that for the move effect's own speed.
            float appliedSpeed = FXManager.EffectSpeed;
            float speedChange = appliedSpeed > Mathf.Epsilon
                ? PlaybackSpeed * GameSettings.AnimationSpeed / appliedSpeed
                : 1f;
            foreach (ParticleSystem particles in fx.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = particles.main;
                main.simulationSpeed *= speedChange;
            }

            // Down on the hex's face instead of the entity's raised standing point, and set back a little behind
            // the entity on screen.
            Vector3 downToHex = entityTransform.parent != null
                ? entityTransform.parent.TransformVector(-boardLocalOffset)
                : -boardLocalOffset;
            fx.transform.position = entityTransform.position + downToHex -
                                    screenDirection.normalized * (BackOffsetHexes * HexWorldSpacing());

            // Moving down the screen, the effect is behind the entity, so it draws under it.
            Vector3 screenUp = mainCamera != null ? mainCamera.transform.up : Vector3.up;
            if (Vector3.Dot(screenDirection, screenUp) < 0f && entity.TryGetBodyRenderer(out Renderer body))
            {
                foreach (Renderer fxRenderer in fx.GetComponentsInChildren<Renderer>(true))
                    fxRenderer.sortingOrder = body.sortingOrder - 1;
            }
        }

        // The world distance between neighboring hexes.
        private static float HexWorldSpacing()
        {
            if (HexGridManager.Instance == null)
                return 1f;

            return Vector3.Distance(
                HexGridManager.Instance.GetHexWorldPosition(Vector2Int.zero),
                HexGridManager.Instance.GetHexWorldPosition(
                    HexGridManager.MoveHex(Vector2Int.zero, HexGridManager.HexDirections[0], 1)));
        }

        private static bool TryGetHexWorldPosition(Vector2Int coords, out Vector3 position)
        {
            position = Vector3.zero;

            if (HexGridManager.Instance == null ||
                !HexGridManager.Instance._hexObjects.TryGetValue(coords, out GameObject hexObject) ||
                hexObject == null)
            {
                return false;
            }

            position = hexObject.transform.position;
            return true;
        }
    }
}
