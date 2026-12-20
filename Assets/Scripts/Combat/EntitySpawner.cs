using System.Collections.Generic;
using Cards.Actions;
using Entities;
using ScriptableObjects;
using UnityEngine;
using Util;

namespace StateManager.Combat
{
    /// <summary>
    /// Creates fight entities from enemies database entries and puts them on the board. It doesn't add them to
    /// the fight's entity list; the caller does, so it can also update the turn order.
    /// </summary>
    public class EntitySpawner
    {
        private readonly EnemiesData _enemiesData;
        private readonly Transform _boardContainer;

        public EntitySpawner(EnemiesData enemiesData, Transform boardContainer)
        {
            _enemiesData = enemiesData;
            _boardContainer = boardContainer;
        }

        /// <summary>Looks up an entry by name, logging why when it can't (what names the caller, for the log).</summary>
        public bool TryGetEntry(string entityName, string what, out EnemiesData.EnemyEntry entry)
        {
            entry = null;
            if (_enemiesData == null)
            {
                Debug.LogError($"Cannot spawn {what} '{entityName}' because enemiesData is not set.");
                return false;
            }

            entry = _enemiesData.Get(entityName);
            if (entry == null)
                Debug.LogError($"Cannot spawn {what} '{entityName}': there's no entry with that name in the enemies database.");

            return entry != null;
        }

        /// <summary>
        /// Spawns each of an encounter's enemies on the matching position. Unknown names are logged and skipped.
        /// </summary>
        public List<AbstractEntity> SpawnEncounter(List<string> enemyNames, List<Vector2Int> positions)
        {
            if (positions.Count < enemyNames.Count)
                throw new System.Exception($"Not enough spawn spots: {positions.Count} for {enemyNames.Count} enemies.");

            List<AbstractEntity> spawned = new List<AbstractEntity>();
            for (int i = 0; i < enemyNames.Count; i++)
            {
                if (!TryGetEntry(enemyNames[i], "encounter enemy", out EnemiesData.EnemyEntry entry))
                    continue;

                AbstractEntity entity = Spawn(entry, positions[i], false);
                if (entity != null)
                    spawned.Add(entity);
            }

            return spawned;
        }

        /// <summary>
        /// Spawns an entity at full health. placeOnBoardImmediately: put it on its tile now (for spawns
        /// mid-fight); otherwise it slides on with everyone else as the fight starts.
        /// </summary>
        public AbstractEntity Spawn(EnemiesData.EnemyEntry entry, Vector2Int position, bool placeOnBoardImmediately)
        {
            AbstractEntity entity = _enemiesData.Spawn(entry, _boardContainer);
            if (entity == null)
                return null;

            entity.positionRowCol = position;
            entity.Health = entity.initialHealth;
            ApplyStartingStatuses(entity, entry);
            if (placeOnBoardImmediately)
            {
                entity.MoveEntity(position);
                SnapToLerpTarget(entity);
            }

            return entity;
        }

        // The statuses an entry always starts with, like Failsafe on an elite.
        private static void ApplyStartingStatuses(AbstractEntity entity, EnemiesData.EnemyEntry entry)
        {
            if (entry.startingStatuses == null || entry.startingStatuses.Count == 0)
                return;

            RandomState statusRandom = RunInfo.NewRandom("starting_status:" + entry.enemyName);
            foreach (EnemiesData.StartingStatus starting in entry.startingStatuses)
            {
                if (starting != null && starting.amount > 0)
                    entity.ApplyStatus(ApplyStatusToEntityAction.CreateStatus(starting.status, starting.amount, statusRandom));
            }
        }

        // LerpPosition.Start() resets its target to wherever the object is on its first frame. An entity spawned
        // mid-fight hasn't had that frame yet, so it would stay where it was created (the board's origin) instead
        // of going to its tile. Putting it on its target first makes Start keep that spot.
        private static void SnapToLerpTarget(AbstractEntity entity)
        {
            LerpPosition lerpPosition = entity.GetComponent<LerpPosition>();
            if (lerpPosition == null)
                return;

            if (lerpPosition.isLocal)
            {
                entity.transform.localPosition = lerpPosition.targetLocation;
                entity.transform.localRotation = lerpPosition.targetRotation;
            }
            else
            {
                entity.transform.position = lerpPosition.targetLocation;
                entity.transform.rotation = lerpPosition.targetRotation;
            }
        }
    }
}
