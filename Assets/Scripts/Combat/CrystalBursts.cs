using System.Collections.Generic;
using System.Linq;
using WorldEvents;
using Entities;
using Grid;
using UnityEngine;

namespace StateManager.Combat
{
    /// <summary>
    /// Crystals burst when attacked: the crystal attacks every enemy and every other crystal within
    /// <see cref="BurstRadius"/> for <see cref="BurstDamage"/>. A crystal hit by a burst bursts too, so crystals set
    /// each other off in a chain. Each crystal bursts at most once per play (one card, one enemy action, one tile
    /// trigger), so two crystals can't keep setting each other off.
    /// </summary>
    public class CrystalBursts
    {
        /// <summary>The enemies database entry that is a crystal.</summary>
        public const string CrystalEntryName = "Crystal";
        public const int BurstRadius = 2;
        public const int BurstDamage = 5;
        private const string BurstFxKey = "MagicNovaBlue";
        private const string HitFxKey = "LaserExplosionBlue";

        private readonly PlayingState _state;
        // Crystals that already burst during the current play.
        private readonly HashSet<AbstractEntity> _burstThisPlay = new HashSet<AbstractEntity>();
        private WorldEventContext _currentPlay;

        public CrystalBursts(PlayingState state)
        {
            _state = state;
        }

        public static bool IsCrystal(AbstractEntity entity)
        {
            return entity is NonPlayerEntity nonPlayer && nonPlayer.EntryName == CrystalEntryName;
        }

        /// <summary>
        /// Call once an attack has landed, with everyone it hit (alive when it landed). Any crystal among them bursts,
        /// even if the hit killed it. The bursts resolve as part of the same play, so statuses that wait for the
        /// play to finish (like Mark) treat the whole chain as one play.
        /// </summary>
        public void OnAttacked(IEnumerable<AbstractEntity> attacked, WorldEventContext play)
        {
            // Every play has its own context, so a new one means the last play's chain is over.
            if (!ReferenceEquals(play, _currentPlay))
            {
                _currentPlay = play;
                _burstThisPlay.Clear();
            }

            foreach (AbstractEntity crystal in attacked.Where(IsCrystal).ToList())
            {
                if (_burstThisPlay.Add(crystal))
                    Burst(crystal, play);
            }
        }

        private void Burst(AbstractEntity crystal, WorldEventContext play)
        {
            if (HexGridManager.Instance == null)
                return;

            if (FXManager.Instance != null)
                FXManager.Instance.TryPlay(BurstFxKey, crystal.transform.position);

            Dictionary<Vector2Int, int> distances =
                HexGridManager.Instance.CalculateDistanceMap(crystal.positionRowCol, new List<Vector2Int>());

            List<AbstractWorldEvent> attacks = _state.entities
                .Where(target => target != null &&
                                 target != crystal &&
                                 target.Health > 0 &&
                                 (target.entityType == EntityType.Enemy || IsCrystal(target)) &&
                                 distances.TryGetValue(target.positionRowCol, out int distance) &&
                                 distance <= BurstRadius)
                .Select(target => (AbstractWorldEvent)new AttackWorldEvent(
                    target.positionRowCol, BurstDamage, manual: false, hitFxKey: HitFxKey))
                .ToList();

            if (attacks.Count == 0)
                return;

            // The crystal's attacks follow the usual rules (height, tiles, the targets' statuses). Passing the
            // play's context keeps them part of that play instead of finishing it early.
            WorldEventPipeline.ActivateResolved(WorldEventPipeline.Apply(attacks, crystal), crystal, play);
        }
    }
}
