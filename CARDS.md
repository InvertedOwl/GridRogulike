# Card Compendium

| | Total | Common | Uncommon | Rare | In Shop |
|:--|:--:|:--:|:--:|:--:|:--:|
| **Playable cards** | **19** | 8 | 7 | 4 | 16 |

> Costs shown are the final in-game cost (sum of action costs × 0.75, rounded).

---

## Starter Deck

The **basic** deck, 9 cards:

| Qty | Card | Cost | Effect |
|:--:|:--|:--:|:--|
| ×4 | **Quick Strike** | 1 | Deal 6 damage |
| ×4 | **Block** | 1 | Gain 6 Shield |
| ×1 | **Planted** | 1 | Deal 5 damage, +4 damage if you haven't moved this turn |

---

## Direct Offense

| Card | Rarity | Cost | Target | Effect | Shop |
|:--|:--|:--:|:--|:--|:--:|
| **Quick Strike** <sub>`Slash`</sub> | Common | 1 | Enemy, range 1 | Deal **6** damage. | No |
| **Lance** | Common | 1 | Enemy, range 2 | Deal **4** damage. | Yes |
| **Finishing Blow** | Uncommon | 1 | Enemy, range 1 | Deal **10** damage. Scrap this card. | Yes |
| **Crush** | Rare | 3 | Enemy, range 1 | Deal **20** damage. | Yes |

## Conditional Offense

| Card | Rarity | Cost | Target | Effect | Shop |
|:--|:--|:--:|:--|:--|:--:|
| **Planted** | Common | 1 | Enemy, range 1 | Deal **5** damage. Deal **4** more if you haven't moved this turn. | No |
| **Swift** | Uncommon | 1 | Enemy, range 1 | Deal **4** damage, plus **4** for each tile moved this turn. | Yes |
| **Surrounded** | Rare | 2 | Enemy, range 1 | Deal **10** damage. Deal **10** more if 2+ enemies are adjacent to you. | Yes |

## Area Offense

| Card | Rarity | Cost | Target | Effect | Shop |
|:--|:--|:--:|:--|:--|:--:|
| **Wild Swipe** | Uncommon | 2 | All enemies within 1 | Deal **9** damage to every enemy within 1 tile. | Yes |

## Player Displacement

| Card | Rarity | Cost | Target | Effect | Shop |
|:--|:--|:--:|:--|:--|:--:|
| **Force** | Common | 2 | Enemy, range 1 | Deal **5** damage, then push yourself **1** tile away from the target. | Yes |
| **Warp** | Rare | 0 | Random enemy | Swap positions with a random enemy. Scrap this card. | Yes |

## Direct Defense

| Card | Rarity | Cost | Target | Effect | Shop |
|:--|:--|:--:|:--|:--|:--:|
| **Block** | Common | 1 | Self | Gain **6** Shield. | No |
| **Heavy Shield** | Common | 2 | Self | Gain **14** Shield. | Yes |

## Conditional Defense

| Card | Rarity | Cost | Target | Effect | Shop |
|:--|:--|:--:|:--|:--|:--:|
| **Close Encounter** | Common | 1 | Self | Gain **3** Shield, plus **4** for each adjacent enemy. | Yes |
| **Fall Back** | Uncommon | 1 | Self | Gain **5** Shield. Gain **5** more if you've dealt at least 10 damage this turn. | Yes |

## Conversion

| Card | Rarity | Cost | Target | Effect | Shop |
|:--|:--|:--:|:--|:--|:--:|
| **Dropped** | Uncommon | 1 | Enemy, range 1 | Deal damage equal to **75%** of your current Shield, then lose all Shield. | Yes |
| **Quick Footed** | Rare | 1 | Enemy, range 1 | Deal **2** damage for each tile moved this combat. | Yes |

## Draw & Tempo

| Card | Rarity | Cost | Target | Effect | Shop |
|:--|:--|:--:|:--|:--|:--:|
| **Quick Draw** | Uncommon | 0 | Self | Draw **2** cards. This card's cost goes up by 1. | Yes |
| **Opening Act** | Uncommon | 0 | Enemy, range 1 | Deal **4** damage. Gain **1** energy if this is the first card played this turn. Scrap this card. | Yes |

## Setup

| Card | Rarity | Cost | Target | Effect | Shop |
|:--|:--|:--:|:--|:--|:--:|
| **Mark** | Common | 1 | Enemy, range 1 | Deal **5** damage, then **Mark** the target. | Yes |

---

## Developer Cards

Only in the **developer** starting deck (×2 each). They never appear in the shop.

| Card | Rarity | Cost | Target | Effect |
|:--|:--|:--:|:--|:--|
| **Developer Attack** | Developer | 0 | All enemies | Deal **1000** damage to every enemy. |
| **Developer Push** | Developer | 0 | None | Push all enemies away **1000** tiles. |
| **Developer Shield** | Developer | 0 | None | Gain **1000** Shield. |

---

## Keywords

| Keyword | Meaning |
|:--|:--|
| **Shield** | Absorbs incoming damage. |
| **Scrap** | Moves the card to the scrap pile instead of the discard pile, so it won't come back this combat. |
| **Mark** | Every hit from the next card that attacks a Marked enemy deals **double damage**, then the Mark is removed. A card that hits and then Marks (like Mark itself) leaves the enemy Marked again. Mark doesn't stack and lasts between turns. |
| **Range N** | The target must be within N tiles of you. |

---

<details>
<summary>Dev notes: in-game text that doesn't match behavior</summary>

- **Surrounded:** the bonus line reads *"10 damage if you have not moved this turn"* in game, but the code checks for **2+ adjacent enemies**. The text was copied from `AttackIfNotMovedAction`. See [`AttackIfSurroundedAction.cs:93`](Assets/Scripts/Cards/Actions/AttackIfSurroundedAction.cs:93) (and line 99 for the preview text).

</details>
