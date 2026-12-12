using System.Collections.Generic;
using WorldEvents;
using Entities;
using UnityEngine;

namespace StateManager.Combat
{
    /// <summary>
    /// Makes enemies tougher deeper into the map: more health and more damage for every map layer from the
    /// start layer on. The run's first fight is the exception: its enemies get a fixed share of their health
    /// instead, to ease the player in. Neutrals and allies are never scaled.
    /// </summary>
    public class EnemyScaling
    {
        // The map's start node is layer 0, and layer 1 is always a regular fight.
        private const int FirstBattleLayer = 1;

        private readonly int _startLayer;
        private readonly float _healthPerLayer;
        private readonly float _damagePerLayer;
        private readonly float _firstBattleHealth;

        public EnemyScaling(int startLayer, float healthPerLayer, float damagePerLayer, float firstBattleHealth)
        {
            _startLayer = startLayer;
            _healthPerLayer = healthPerLayer;
            _damagePerLayer = damagePerLayer;
            _firstBattleHealth = firstBattleHealth;
        }

        private static bool IsFirstBattle => PlayingState.MapProgressLayer == FirstBattleLayer;
        private int Steps => Mathf.Max(0, PlayingState.MapProgressLayer - _startLayer + 1);
        private float HealthMultiplier => IsFirstBattle ? _firstBattleHealth : 1f + Steps * _healthPerLayer;
        private float DamageMultiplier => 1f + Steps * _damagePerLayer;

        public void ApplyHealth(IEnumerable<AbstractEntity> entities)
        {
            foreach (AbstractEntity entity in entities)
                ApplyHealth(entity);
        }

        public void ApplyHealth(AbstractEntity entity)
        {
            float multiplier = HealthMultiplier;
            // Neutrals keep their health: they used to be a separate entity class that never scaled.
            if (entity is not NonPlayerEntity ||
                entity.entityType != EntityType.Enemy ||
                Mathf.Approximately(multiplier, 1f))
                return;

            entity.initialHealth = Scale(entity.initialHealth, multiplier);
            entity.Health = entity.initialHealth;
        }

        /// <summary>Scales the damage of an enemy's attacks, in place. Returns the same list.</summary>
        public List<AbstractWorldEvent> ApplyDamage(List<AbstractWorldEvent> events)
        {
            float multiplier = DamageMultiplier;
            if (Mathf.Approximately(multiplier, 1f))
                return events;

            foreach (AbstractWorldEvent worldEvent in events)
            {
                if (worldEvent is AttackWorldEvent attack)
                    attack.amount = Mathf.RoundToInt(Scale(attack.amount, multiplier));
            }

            return events;
        }

        // Rounds to a whole number, and never scales a positive amount below 1.
        private static float Scale(float amount, float multiplier)
        {
            return amount <= 0f ? amount : Mathf.Max(1f, Mathf.Round(amount * multiplier));
        }
    }
}
