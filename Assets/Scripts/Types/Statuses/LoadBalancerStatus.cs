using System.Collections.Generic;
using System.Linq;
using Entities;
using StateManager;
using UnityEngine;
using WorldEvents;

namespace Types.Statuses
{
    /// <summary>
    /// Spreads the load: damage dealt to the holder or anyone on its side within Amount hexes of it is split evenly
    /// across all of them, the holder included, each share rounded up. One big hit on a single enemy becomes a small
    /// hit on each, while hits that land on all of them anyway barely change.
    /// </summary>
    public class LoadBalancerStatus : AbstractStatus
    {
        private static readonly List<AbstractEntity> NoSharers = new();

        public LoadBalancerStatus(int amount)
        {
            Amount = amount;
        }

        public override string IconKey => "Within";

        /// <summary>
        /// Everyone damage to target is shared with, target included: the side of the first living load balancer
        /// whose range covers target. Empty when none covers it or it would share with no one else.
        /// </summary>
        public static List<AbstractEntity> SharersOf(AbstractEntity target)
        {
            if (target == null || target.Health <= 0 || GameStateManager.Instance == null)
                return NoSharers;

            PlayingState state = GameStateManager.Instance.GetCurrent<PlayingState>();
            if (state == null)
                return NoSharers;

            foreach (AbstractEntity balancer in state.entities)
            {
                LoadBalancerStatus status = Find(balancer);
                if (status == null ||
                    !EntitySides.AreAllies(balancer, target) ||
                    HexDistance(balancer.positionRowCol, target.positionRowCol) > status.Amount)
                {
                    continue;
                }

                List<AbstractEntity> sharers = state.entities
                    .Where(entity => entity != null &&
                                     entity.Health > 0 &&
                                     EntitySides.AreAllies(balancer, entity) &&
                                     HexDistance(balancer.positionRowCol, entity.positionRowCol) <= status.Amount)
                    .ToList();
                return sharers.Count > 1 ? sharers : NoSharers;
            }

            return NoSharers;
        }

        private static LoadBalancerStatus Find(AbstractEntity entity)
        {
            if (entity == null || entity.Health <= 0 || entity.statusManager == null)
                return null;

            return entity.statusManager.statusList.OfType<LoadBalancerStatus>().FirstOrDefault(status => status.Amount > 0);
        }

        // Steps between two hexes on the board's odd-row offset grid, ignoring walls and holes.
        private static int HexDistance(Vector2Int a, Vector2Int b)
        {
            int aq = a.x - (a.y - (a.y & 1)) / 2;
            int bq = b.x - (b.y - (b.y & 1)) / 2;
            int dq = aq - bq;
            int dr = a.y - b.y;
            return Mathf.Max(Mathf.Abs(dq), Mathf.Abs(dr), Mathf.Abs(dq + dr));
        }

        public override List<AbstractWorldEvent> Modify(List<AbstractWorldEvent> worldEvent)
        {
            return worldEvent;
        }

        public override void OnEndTurn()
        {
        }
    }
}
