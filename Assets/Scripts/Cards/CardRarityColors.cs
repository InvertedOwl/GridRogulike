using UnityEngine;
using Types;

namespace Cards
{
    public class CardRarityColors
    {
        // Title bar colors, kept muted so the target band stays the card's main accent. Each is the
        // old color with ~55% of its saturation removed (blended toward gray of the same brightness)
        // and then darkened to 80%. Old values are noted for reference.
        public static Color GetColor(Rarity rarity) => rarity switch
        {
            Rarity.Developer => new Color(0.425f, 0.217f, 0.221f),  // was 0.781, 0.204, 0.213
            Rarity.Common => new Color(0.215f, 0.360f, 0.470f),     // was 0.153, 0.490, 0.631
            Rarity.Uncommon => new Color(0.332f, 0.427f, 0.424f),   // was 0.302, 0.565, 0.557
            // Rose: green, red and purple are taken by the target band colors (Self, single, area).
            Rarity.Rare => new Color(0.460f, 0.314f, 0.388f),       // was 0.744, 0.336, 0.543
            Rarity.Epic => new Color(0.558f, 0.502f, 0.367f),       // was 0.781, 0.624, 0.248
            Rarity.Legendary => new Color(0.504f, 0.394f, 0.258f),  // was 0.778, 0.471, 0.094
            Rarity.Mythic => new Color(0.425f, 0.217f, 0.221f),     // was 0.781, 0.204, 0.213
            _ => Color.black
        };
    }
}