using ScriptableObjects;
using Spine.Unity;
using UnityEngine;
using UnityEngine.UI;

namespace Entities.Enemies
{
    /// <summary>
    /// Lives on the base enemy prefab and turns it into one specific enemy from an Enemies Database
    /// entry. Every enemy and neutral spawns from that one prefab; this fills in its stats, brain,
    /// character and where its health bar, status icons and intent bubble sit. The game calls Apply
    /// right after spawning, and the enemy inspector calls it on its preview copy.
    /// </summary>
    public class EnemyRig : MonoBehaviour
    {
        // Enemy Spine meshes have always been squashed to 40% depth so they stay flat on the tilted board.
        private const float CharacterDepthScale = 0.4f;

        [SerializeField] private NonPlayerEntity entity;
        [SerializeField] private EnemyBrainBehavior brainBehavior;

        [Header("Look")]
        [Tooltip("Moved and scaled by the enemy's character offset and scale. Holds the sprite and the Spine character.")]
        [SerializeField] private Transform display;
        [Tooltip("Shows the enemy's sprite when it has no Spine character.")]
        [SerializeField] private SpriteRenderer spriteRenderer;
        // Inactive in the prefab until Apply sets the enemy's skeleton. It holds a placeholder skeleton only
        // because Spine's prefab import builds a mesh for every Spine renderer and fails on an empty one;
        // Apply always replaces it before the character first wakes up.
        [Tooltip("Spine character. Inactive in the prefab with a placeholder skeleton; every enemy replaces it on spawn.")]
        [SerializeField] private SkeletonAnimation character;
        [SerializeField] private Image turnOrderIcon;

        [Header("UI placement")]
        [SerializeField] private Transform healthBar;
        [SerializeField] private RectTransform statusIcons;
        [SerializeField] private RectTransform intent;

        public NonPlayerEntity Entity => entity;
        public Transform Display => display;
        public SkeletonAnimation Character => character;
        public SpriteRenderer Sprite => spriteRenderer;
        public Transform HealthBar => healthBar;
        public RectTransform StatusIcons => statusIcons;
        public RectTransform Intent => intent;

        public void Apply(EnemiesData.EnemyEntry entry)
        {
            gameObject.name = string.IsNullOrEmpty(entry.enemyName) ? "Enemy" : entry.enemyName;
            entity.EntryName = entry.enemyName ?? string.Empty;
            entity.ImmuneToEnemies = entry.side == EnemiesData.Side.Neutral && entry.immuneToEnemies;

            entity.entityType = entry.EntityType;
            entity.initialHealth = entry.maxHealth;
            entity.Health = entry.maxHealth;

            // Neutrals never take a turn, and an enemy or ally without a brain just stands there.
            bool thinks = entry.TakesTurns && entry.brain != null;
            brainBehavior.Configure(entry.brain, entry.moveBudget);
            brainBehavior.enabled = thinks;
            entity.behavior = thinks ? brainBehavior : null;

            // Only something with a brain plans, so only it gets an intent bubble. Without this, neutrals and
            // brainless enemies would keep the prefab's example bubble, since the planner never touches them.
            intent.gameObject.SetActive(thinks);

            ApplyLook(entry);
            ApplyUiPlacement(entry);
        }

        private void ApplyLook(EnemiesData.EnemyEntry entry)
        {
            display.localPosition = entry.characterOffset;
            display.localScale = Vector3.one * entry.characterScale;

            bool animated = entry.skeleton != null;
            if (animated)
            {
                character.transform.localPosition = Vector3.zero;
                character.transform.localScale = new Vector3(1f, 1f, CharacterDepthScale);
                character.skeletonDataAsset = entry.skeleton;

                // Activating runs Spine's Awake, which builds the skeleton from the asset just set.
                // Re-initialize when it was already active (a preview being re-applied) or in the editor,
                // where Awake doesn't always run on activation.
                bool wasActive = character.gameObject.activeSelf;
                character.gameObject.SetActive(true);
                if (wasActive || !Application.isPlaying)
                    character.Initialize(true);
            }
            else
            {
                character.gameObject.SetActive(false);
            }

            entity.skeletonAnimation = animated ? character : null;

            spriteRenderer.sprite = animated ? null : entry.sprite;
            spriteRenderer.enabled = !animated && entry.sprite != null;

            if (entry.turnOrderIcon != null)
                turnOrderIcon.sprite = entry.turnOrderIcon;
        }

        // Only moves the health bar, status icons and intent bubble; the enemy inspector calls this alone
        // while you drag them around in its preview.
        public void ApplyUiPlacement(EnemiesData.EnemyEntry entry)
        {
            Vector3 healthBarPosition = healthBar.localPosition;
            healthBarPosition.y = entry.healthBarHeight;
            healthBar.localPosition = healthBarPosition;

            statusIcons.anchoredPosition = new Vector2(statusIcons.anchoredPosition.x, entry.statusIconsHeight);
            intent.anchoredPosition = new Vector2(intent.anchoredPosition.x, entry.intentHeight);
        }
    }
}
