using System.Collections.Generic;
using WorldEvents;
using Entities;
using UnityEngine;

namespace Cards.Actions
{
    /// <summary>
    /// An enemy attack on a fixed set of board tiles, all hit at once. The tiles are worked out when
    /// the enemy plans (from where it will stand), so the intent shows exactly what will be hit.
    /// </summary>
    public class AreaAttackAction : AttackAction
    {
        private readonly List<Vector2Int> _tiles;

        public IReadOnlyList<Vector2Int> Tiles => _tiles;

        public AreaAttackAction(
            int baseCost,
            string color,
            AbstractEntity entity,
            IEnumerable<Vector2Int> tiles,
            int amount,
            string hitFxKey = AttackWorldEvent.DefaultAttackHitFxKey)
            : base(baseCost, color, entity, amount, hitFxKey)
        {
            _tiles = tiles != null ? new List<Vector2Int>(tiles) : new List<Vector2Int>();
        }

        public override List<AbstractWorldEvent> Activate(CardPlayContext context)
        {
            List<AbstractWorldEvent> worldEvents = new List<AbstractWorldEvent>();
            foreach (Vector2Int tile in _tiles)
            {
                worldEvents.Add(new AttackWorldEvent(tile, _amount, manual: false, hitFxKey: HitFxKey));
            }

            return worldEvents;
        }

        public override string GetText()
        {
            return $"{Amount} <attack> to {_tiles.Count} tiles";
        }

        public override string GetText(CardActionPreview preview)
        {
            int finalAmount = preview.GetFirstFinalValue(CardPreviewKeys.Damage, Amount);
            return $"{preview.FormatValue("<attack>", Amount, finalAmount)} to {_tiles.Count} tiles";
        }

        public override string ToString()
        {
            return $"Area attack {_tiles.Count} tiles D:{_amount}";
        }
    }
}
