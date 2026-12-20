using System;
using System.Collections.Generic;
using Cards.Actions;
using Entities;
using Entities.Enemies;
using Spine.Unity;
using UnityEngine;

namespace ScriptableObjects
{
    /// <summary>
    /// Every enemy, neutral and ally in the game. They all spawn from one base prefab; each entry holds
    /// everything that makes one of them different, and the prefab's EnemyRig applies it on spawn.
    /// </summary>
    [CreateAssetMenu(fileName = "EnemiesDatabase", menuName = "Game/Enemies Database")]
    public class EnemiesData : ScriptableObject
    {
        // New sides go at the end: entries store the side as a number.
        public enum Side
        {
            Enemy,
            Neutral,
            Ally
        }

        [Serializable]
        public class EnemyEntry
        {
            [Tooltip("Encounters and passives refer to this enemy by this name.")]
            public string enemyName;
            public EnemyType enemyType;
            [Tooltip("Enemies take turns and act. Neutrals never take a turn; they stand on the board and can be hit. " +
                     "Allies fight for the player: the player can't hit them, and they act right after the player's turn.")]
            public Side side = Side.Enemy;
            [Tooltip("Neutrals only: enemies' attacks pass over it, so it takes no damage or status from them and doesn't " +
                     "react to them (a crystal doesn't burst). The player, allies and exploding tiles still hit it.")]
            public bool immuneToEnemies;
            [Tooltip("Small picture for menus such as the encounter builder.")]
            public Sprite enemyIconPrefab;

            [Tooltip("Health at the start of a fight, before map-depth scaling.")]
            public int maxHealth = 20;
            [Tooltip("Decides what the enemy does each turn. Leave empty for an enemy that never acts.")]
            public EnemyBrainData brain;
            [Tooltip("How many hexes the brain may move each turn.")]
            public int moveBudget = 3;
            [Tooltip("Statuses it has from the moment it spawns, like Failsafe on an elite that can't be burst down.")]
            public List<StartingStatus> startingStatuses = new List<StartingStatus>();

            [Tooltip("Animated Spine character. Leave empty to show the sprite instead.")]
            public SkeletonDataAsset skeleton;
            [Tooltip("Still picture shown when there's no Spine character.")]
            public Sprite sprite;
            [Tooltip("Where the character sits on its hex.")]
            public Vector3 characterOffset = new Vector3(0f, 0.1f, 0.13f);
            [Tooltip("Size of the character.")]
            public float characterScale = 0.8f;
            [Tooltip("Face shown in the turn order bar. Empty keeps the base prefab's face.")]
            public Sprite turnOrderIcon;

            [Tooltip("Height of the health bar under the character.")]
            public float healthBarHeight = -0.9f;
            [Tooltip("Height of the status icons above the character.")]
            public float statusIconsHeight = 1.6f;
            [Tooltip("Height of the intent bubble that shows what the enemy plans to do.")]
            public float intentHeight = 1.45f;

            public EntityType EntityType => side switch
            {
                Side.Neutral => EntityType.Neutral,
                Side.Ally => EntityType.Friendly,
                _ => EntityType.Enemy
            };

            // Neutrals never take a turn; enemies and allies do when they have a brain.
            public bool TakesTurns => side != Side.Neutral;
        }

        [Serializable]
        public class StartingStatus
        {
            public StatusApplicationType status = StatusApplicationType.Failsafe;
            [Min(1)] public int amount = 1;
        }

        [Tooltip("The one prefab every enemy spawns from. Its EnemyRig applies an entry to it.")]
        [SerializeField] private EnemyRig baseEnemyPrefab;
        [SerializeField] private List<EnemyEntry> enemies = new List<EnemyEntry>();

        private Dictionary<string, EnemyEntry> _lookup;

        public EnemyRig BaseEnemyPrefab => baseEnemyPrefab;

        private void OnValidate()
        {
            // Names can change in the inspector; rebuild the lookup next time it's used.
            _lookup = null;
        }

        private void BuildLookup()
        {
            _lookup = new Dictionary<string, EnemyEntry>();
            foreach (var entry in enemies)
            {
                if (entry != null && !string.IsNullOrEmpty(entry.enemyName))
                    _lookup[entry.enemyName] = entry;
            }
        }

        /// <summary>The entry with this name, or null when there isn't one.</summary>
        public EnemyEntry Get(string key)
        {
            if (_lookup == null) BuildLookup();
            return key != null && _lookup.TryGetValue(key, out var entry) ? entry : null;
        }

        public bool HasKey(string key)
        {
            return Get(key) != null;
        }

        public List<EnemyEntry> GetAllInString(string text)
        {
            if (_lookup == null) BuildLookup();
            var results = new List<EnemyEntry>();
            foreach (var kvp in _lookup)
            {
                if (text.IndexOf(kvp.Key, StringComparison.OrdinalIgnoreCase) >= 0)
                    results.Add(kvp.Value);
            }
            return results;
        }

        /// <summary>Spawns the base enemy prefab under parent and turns it into this entry's enemy.</summary>
        public NonPlayerEntity Spawn(EnemyEntry entry, Transform parent)
        {
            if (baseEnemyPrefab == null)
            {
                Debug.LogError($"{name} has no base enemy prefab, so '{entry.enemyName}' can't spawn.");
                return null;
            }

            EnemyRig rig = Instantiate(baseEnemyPrefab, parent);
            rig.Apply(entry);
            return rig.Entity;
        }
    }
}
