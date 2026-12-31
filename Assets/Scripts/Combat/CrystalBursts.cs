using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using WorldEvents;
using Entities;
using Grid;
using UnityEngine;

namespace StateManager.Combat
{
    /// <summary>
    /// Crystals burst when attacked: the crystal attacks every enemy and every other crystal within
    /// <see cref="BurstRadius"/> for <see cref="BurstDamage"/>. Those are where a burst starts: each burst carries its
    /// own radius and damage on its <see cref="CrystalBurstWorldEvent"/>, which statuses can change before it
    /// lands. A crystal hit by a burst bursts too, so crystals set
    /// each other off in a chain. Each hit of a play starts its own chain, so a card that attacks three times bursts a
    /// crystal three times, but a crystal bursts at most once per chain, so two crystals can't keep setting each
    /// other off. Attacks from one action (an area attack) count as one hit. A burst lands a beat after the hit that set it
    /// off (see <see cref="CrystalBurstWorldEvent"/>), so a chain goes off one crystal at a time.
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
        // The chain each play's latest hit started. Plays can overlap (a tile trigger landing in the middle of a
        // card), so this is kept per play, and forgotten with the play.
        private readonly ConditionalWeakTable<WorldEventContext, Chain> _latestChainByPlay =
            new ConditionalWeakTable<WorldEventContext, Chain>();

        /// <summary>One hit and every burst it leads to. The burst events and their attacks carry it along.</summary>
        public sealed class Chain
        {
            internal Chain(int actionIndex)
            {
                ActionIndex = actionIndex;
            }

            // The action that made the hit (see AbstractWorldEvent.PreviewSourceActionIndex).
            internal int ActionIndex { get; }

            // The crystals the hit itself reached, not counting the ones only bursts reached.
            internal HashSet<AbstractEntity> HitDirectly { get; } = new HashSet<AbstractEntity>();

            internal HashSet<AbstractEntity> Burst { get; } = new HashSet<AbstractEntity>();
        }

        public CrystalBursts(PlayingState state)
        {
            _state = state;
        }

        public static bool IsCrystal(AbstractEntity entity)
        {
            return entity is NonPlayerEntity nonPlayer && nonPlayer.EntryName == CrystalEntryName;
        }

        /// <summary>
        /// Call once an attack has landed, with everyone it hit (alive when it landed). Any crystal among them bursts
        /// next, even if the hit killed it. The bursts are part of the same play, so statuses that wait for the
        /// play to finish (like Mark) treat the whole chain as one play.
        /// </summary>
        public void OnAttacked(IEnumerable<AbstractEntity> attacked, AttackWorldEvent attack, WorldEventContext play)
        {
            
            if (play == null)
                return;

            foreach (AbstractEntity crystal in attacked.Where(IsCrystal).ToList())
            {
                // A burst's attack stays in the burst's chain. Any other attack is a hit of its own.
                Chain chain = attack.crystalChain ?? ChainForHit(crystal, attack.PreviewSourceActionIndex, play);
                if (chain.Burst.Add(crystal))
                {
                    // Through the pipeline first, so statuses (like a power that strengthens crystals) can change
                    // the burst's radius and damage.
                    List<AbstractWorldEvent> burstEvents = WorldEventPipeline.Apply(
                        new List<AbstractWorldEvent> { new CrystalBurstWorldEvent(BurstRadius, BurstDamage, chain) },
                        crystal);
                    WorldEventPipeline.ActivateResolved(burstEvents, crystal, play);
                }
            }
        }

        // The chain a direct hit on the crystal belongs to: the play's latest one while the same action is still
        // hitting other crystals, or a new one for another action or another hit on the same crystal.
        private Chain ChainForHit(AbstractEntity crystal, int actionIndex, WorldEventContext play)
        {
            if (!_latestChainByPlay.TryGetValue(play, out Chain chain) ||
                chain.ActionIndex != actionIndex ||
                chain.HitDirectly.Contains(crystal))
            {
                chain = new Chain(actionIndex);
                _latestChainByPlay.Remove(play);
                _latestChainByPlay.Add(play, chain);
            }

            chain.HitDirectly.Add(crystal);
            return chain;
        }

        /// <summary>
        /// The crystal bursts now: it attacks every enemy and every other crystal within <paramref name="radius"/>
        /// for <paramref name="damage"/>, as part of the play. Called by <see cref="CrystalBurstWorldEvent"/> as it
        /// lands, with its own radius, damage and chain.
        /// </summary>
        public void Burst(AbstractEntity crystal, int radius, int damage, Chain chain, WorldEventContext play)
        {
            if (crystal == null || HexGridManager.Instance == null)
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
                                 distance <= radius)
                .Select(target => (AbstractWorldEvent)new AttackWorldEvent(
                    target.positionRowCol, damage, manual: false, hitFxKey: HitFxKey)
                {
                    crystalChain = chain
                })
                .ToList();

            if (attacks.Count == 0)
                return;

            // The crystal's attacks follow the usual rules (height, tiles, the targets' statuses) and land with the
            // burst. A crystal they hit bursts next, in the same play and chain.
            foreach (AbstractWorldEvent attack in WorldEventPipeline.Apply(attacks, crystal))
                play.Record(attack.ActivateWithResult(crystal, play));
        }
    }
}
