using System.Collections.Generic;
using System.Linq;
using Entities;
using UnityEngine;

namespace StateManager.Combat
{
    /// <summary>
    /// Who acts when in a fight. The player goes first, then allies (so they act at the end of the player's
    /// turn), then everyone else. Each group keeps the order it spawned in. Indices point into the fight's
    /// entity list, which this reads but doesn't change.
    /// </summary>
    public class TurnOrder
    {
        private readonly List<AbstractEntity> _entities;
        // Whose turn it is, kept so rebuilding the order (after a death or spawn) stays on them.
        private AbstractEntity _currentEntity;

        /// <summary>Entity-list indices in the order they act. The turn indicator draws from this.</summary>
        public List<int> Indices { get; } = new();

        /// <summary>Position in <see cref="Indices"/> of whoever's turn it is; -1 before the first turn.</summary>
        public int CurrentIndex { get; private set; }

        public AbstractEntity Current => _entities[Indices[CurrentIndex]];

        public TurnOrder(List<AbstractEntity> entities)
        {
            _entities = entities;
        }

        /// <summary>Forgets whose turn it is, so the next <see cref="TryAdvance"/> starts the first turn.</summary>
        public void Reset()
        {
            _currentEntity = null;
            CurrentIndex = -1;
        }

        // If it's someone's turn, it stays theirs.
        public void Rebuild()
        {
            Indices.Clear();

            for (int group = 0; group < 3; group++)
            {
                for (int i = 0; i < _entities.Count; i++)
                {
                    if (Group(_entities[i]) == group)
                        Indices.Add(i);
                }
            }

            if (_currentEntity != null)
            {
                int position = Indices.FindIndex(index => _entities[index] == _currentEntity);
                if (position >= 0)
                    CurrentIndex = position;
            }
        }

        // Keeps the current position in range after entities were removed. The next advance moves past it.
        public void ClampCurrentIndex()
        {
            CurrentIndex = Mathf.Clamp(CurrentIndex, -1, Indices.Count - 1);
        }

        /// <summary>
        /// Moves to the next entity that takes turns (neutrals never do). False when no one in the order can act.
        /// </summary>
        public bool TryAdvance(out AbstractEntity next)
        {
            next = null;
            if (Indices.Count == 0)
            {
                Debug.LogWarning("No turn order entries exist.");
                return false;
            }

            for (int attempts = 0; attempts < Indices.Count; attempts++)
            {
                CurrentIndex = (CurrentIndex + 1) % Indices.Count;
                int entityIndex = Indices[CurrentIndex];
                if (entityIndex < 0 || entityIndex >= _entities.Count)
                    continue;

                if (_entities[entityIndex].entityType == EntityType.Neutral)
                    continue;

                next = _entities[entityIndex];
                _currentEntity = next;
                return true;
            }

            Debug.LogWarning("All entities in turn order are Neutral (or invalid).");
            return false;
        }

        /// <summary>Whether it's this entity's turn right now.</summary>
        public bool IsTakingTurn(AbstractEntity entity)
        {
            return CurrentIndex >= 0 &&
                   CurrentIndex < Indices.Count &&
                   Indices[CurrentIndex] < _entities.Count &&
                   _entities[Indices[CurrentIndex]] == entity;
        }

        public bool IsPlayerTurn()
        {
            if (Indices.Count == 0 || CurrentIndex < 0 || CurrentIndex >= Indices.Count)
                return false;

            int entityIndex = Indices[CurrentIndex];
            return entityIndex >= 0 &&
                   entityIndex < _entities.Count &&
                   _entities[entityIndex].entityType == EntityType.Player;
        }

        // Whether first takes its turn before second in a round.
        public bool ActsBefore(AbstractEntity first, AbstractEntity second)
        {
            int firstGroup = Group(first);
            int secondGroup = Group(second);
            if (firstGroup != secondGroup)
                return firstGroup < secondGroup;

            return _entities.IndexOf(first) < _entities.IndexOf(second);
        }

        // The living non-player entities in the order they act: allies, then enemies.
        public List<NonPlayerEntity> LivingNonPlayers()
        {
            return _entities
                .OfType<NonPlayerEntity>()
                .Where(entity => entity != null && entity.Health > 0)
                .OrderBy(Group)
                .ToList();
        }

        private static int Group(AbstractEntity entity)
        {
            if (entity == null)
                return 2;

            if (entity.entityType == EntityType.Player)
                return 0;

            return entity.entityType == EntityType.Friendly ? 1 : 2;
        }
    }
}
