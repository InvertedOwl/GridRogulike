using System;
using System.Collections.Generic;
using System.Linq;
using Cards;
using WorldEvents;
using Entities;
using Grid;
using StateManager;
using Types.Passives;
using UnityEngine;
using UnityEngine.Rendering;
using Util;

namespace Types.Tiles
{
    public class TileData
    {
        public static readonly Dictionary<string, TileEntry> tiles = new Dictionary<string, TileEntry>()
        {
            //Look at the top 3 cards of the draw pile. Pick one to draw.
            ["Foresight"] = new (
                "Foresight",
                "<b><u>On enter:</u></b> Look at the top 3 random cards in your draw pile. Draw one.",
                TileSetEnum.Purple,
                true,
                Rarity.Common,
                TileType.Good,
                (e, card, context) => e,
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>>
                {
                    [TriggerEventTime.Land] = (context) => new List<AbstractWorldEvent>
                    {
                        new SeeCardsThenPickWorldEvent(3)
                    }
                },
                icon: "foresight",
                pairedTilesEntry: new PairedTilesEntry(TileSetEnum.Purple, 2, null, null, null, "Draw a card.")),

            ["Stumble"] = new (
                "Stumble",
                "<b><u>On enter:</u></b> Once per turn gain 2 <sprite name=\"footsteps\">, move in a random direction.",
                TileSetEnum.Green,
                true,
                Rarity.Common,
                TileType.Good,
                (e, card, context) => e,
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>>
                {
                    [TriggerEventTime.Land] = (context) => new List<AbstractWorldEvent>
                    {
                        new GainStepsWorldEvent(2),
                        new RandomMoveWorldEvent(1, context.GetRandom("randomdir"))
                    }
                },
                icon: "stumble", triggerLimit: TileTriggerLimit.OncePerTurn),

            ["Refund"] = new (
                "Refund",
                "<b><u>Once per turn:</u></b> When you play a card costing 2+ <sprite name=\"energyicon\"> here, gain 1 <sprite name=\"energyicon\">.",
                TileSetEnum.Green,
                true,
                Rarity.Common,
                TileType.Good,
                (e, card, context) =>
                {
                    if (card.Cost >= 2)
                    {
                        e.Add(new GainEnergyWorldEvent(1));
                        PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
                    }

                    return e;
                },
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>> {},
                icon: "refund",
                triggerLimit: TileTriggerLimit.OncePerTurn,
                shouldMarkAsTriggered: (e, card, context) => { return card.Cost >= 3; }),

            ["Stride"] = new (
                "Stride",
                "<b><u>On enter:</u></b> Draw cards equal to tiles moved this turn.",
                TileSetEnum.Purple,
                true,
                Rarity.Common,
                TileType.Good,
                (e, card, context) => e,
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>>
                {
                    [TriggerEventTime.Land] = (context) => new List<AbstractWorldEvent>
                    {
                        new DrawCardWorldEvent(BattleStats.TilesMovedThisTurn + 1)
                    }
                },
                icon: "stride"),

            ["Cornered"] = new (
                "Cornered",
                "<b><u>On enter:</u></b> Gain 5 <sprite name=\"shield\"> for each adjacent enemy.",
                TileSetEnum.Blue,
                true,
                Rarity.Common,
                TileType.Good,
                (e, card, context) => e,
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>>
                {
                    [TriggerEventTime.Land] = (context) =>
                    {
                        PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
                        int numberOfAdjacentEnemies = 0;


                        foreach (Vector2Int adjacentHex in HexGridManager.AdjacentHexes(playingState.player.positionRowCol))
                        {
                            if (playingState.EntitiesOnHex(adjacentHex, out var list))
                            {
                                numberOfAdjacentEnemies += 1;
                            }
                        }

                        return new List<AbstractWorldEvent>
                        {
                            new ShieldWorldEvent(numberOfAdjacentEnemies * 5)
                        };
                    }
                },
                icon: "cornered"),


            ["HeadStart"] = new (
                "Head Start",
                "<b><u>Start turn here:</u></b> Gain 1 <sprite name=\"footsteps\">.",
                TileSetEnum.Green,
                true,
                Rarity.Common,
                TileType.Good,
                (e, card, context) => e,
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>>
                {
                    [TriggerEventTime.StartTurn] = (context) =>
                    {
                        return new List<AbstractWorldEvent>
                        {
                            new GainStepsWorldEvent(1)
                        };
                    }
                },
                icon: "headstart"),

            ["Momentum"] = new (
                "Momentum",
                "<b><u>Played cards:</u></b> Deal 1 additional damage for each tile moved this combat.",
                TileSetEnum.Red,
                true,
                Rarity.Common,
                TileType.Good,
                (e, card, context) =>
                {
                    foreach (AbstractWorldEvent worldEvent in e)
                    {
                        if (worldEvent is AttackWorldEvent attackWorldEvent)
                        {
                            attackWorldEvent.amount += BattleStats.TilesMovedThisBattle;
                        }
                    }

                    return e;
                },
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>>
                {},
                icon: "momentum"),


            ["Stacked"] = new (
                "Stacked",
                "<b><u>Played cards:</u></b> When drawing more cards, draw 1 extra.",
                TileSetEnum.Purple,
                true,
                Rarity.Common,
                TileType.Good,
                (e, card, context) =>
                {
                    foreach (AbstractWorldEvent worldEvent in e)
                    {
                        if (worldEvent is DrawCardWorldEvent attackWorldEvent)
                        {
                            attackWorldEvent._cardsToDraw += 1;
                        }
                    }

                    return e;
                },
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>>
                    {},
                icon: "stacked"),

            ["RestlessStep"] = new (
                "Restless Step",
                "<b><u>On enter:</u></b> Gain 1 <sprite name=\"footsteps\">. You must move before playing cards.",
                TileSetEnum.Green,
                true,
                Rarity.Common,
                TileType.Good,
                (e, card, context) => e,
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>>
                {
                    [TriggerEventTime.Land] = (context) =>
                    {
                        return new List<AbstractWorldEvent>
                        {
                            new GainStepsWorldEvent(1),
                            new AddMoveBeforeCardRestrictionWorldEvent()
                        };
                    }
                },
                icon: "restlessstep"),

            ["Ignite"] = new (
                "Ignite",
                "<b><u>On enter:</u></b> Gain 1 <sprite name=\"energyicon\">. A random card in your hand gains Burning,",
                TileSetEnum.Green,
                true,
                Rarity.Common,
                TileType.Good,
                (e, card, context) => e,
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>>
                {
                    [TriggerEventTime.Land] = (context) =>
                    {
                        return new List<AbstractWorldEvent>
                        {
                            new GainEnergyWorldEvent(1),
                            new AddCardStatusToRandomHandWorldEvent("burning")
                        };
                    }
                },
                icon: "ignite"),

            ["Countdown"] = new (
                "Countdown",
                "<b><u>Counts down.</u></b>  At 0, deal 60 <sprite name=\"damage4\"> to anything here.",
                TileSetEnum.Red,
                true,
                Rarity.Common,
                TileType.Bad,
                (e, card, context) => e,
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>>(),
                icon: "countdown3",
                triggerLimit: TileTriggerLimit.None,
                shouldMarkAsTriggered: null,
                countdownEffect: new TileCountdownEffect(
                    3,
                    new[] { "countdown3", "countdown2", "countdown1" },
                    "Damage4",
                    "none",
                    60)),

            ["BloodyBattery"] = new (
                "Bloody Battery",
                "<b><u>On enter:</u></b> Gain 1 <sprite name=\"energyicon\"> and take 5 <sprite name=\"damage4\">.",
                TileSetEnum.Green,
                true,
                Rarity.Common,
                TileType.Good,
                (e, card, context) => e,
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>>
                {
                    [TriggerEventTime.Land] = (context) =>
                    {
                        return new List<AbstractWorldEvent>
                        {
                            new GainEnergyWorldEvent(1),
                            new DamageSelfWorldEvent(5)
                        };
                    }
                },
                icon: "bloodbattery"),

            ["HouseEdge"] = new (
                "House Edge",
                "<b><u>Played Cards:</u></b> 25% chance to play it twice, 75% to not play.",
                TileSetEnum.Purple,
                true,
                Rarity.Common,
                TileType.Good,
                (e, card, context) =>
                {
                    if (context.PreviewMode)
                    {
                        return e;
                    }

                    int val = context.GetRandom("dice").Next(100);
                    if (val < 25)
                    {
                        e.AddRange(CopyEventsForRepeat(e));
                        return e;
                    }
                    else
                    {
                        return new List<AbstractWorldEvent>();
                    }
                },
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>> {},
                icon: "houseedge"),

            ["GlassEdge"] = new (
                "Glass Edge",
                "<b><u>Played Cards:</u></b> Double attack damage from this tile, but increase damage received by 50%.",
                TileSetEnum.Red,
                true,
                Rarity.Common,
                TileType.Good,
                (e, card, context) =>
                {
                    foreach (AbstractWorldEvent worldEvent in e)
                    {
                        if (worldEvent is AttackWorldEvent attackWorldEvent)
                        {
                            attackWorldEvent.amount *= 2;
                        }
                    }

                    return e;
                },
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>> {},
                icon: "glassedge",
                incomingEventModifier: (e, context) =>
                {
                    if (context.Entity == null || context.Entity.entityType != EntityType.Player)
                    {
                        return e;
                    }

                    foreach (AbstractWorldEvent worldEvent in e)
                    {
                        if (worldEvent is AttackWorldEvent attackWorldEvent)
                        {
                            attackWorldEvent.amount = Mathf.CeilToInt(attackWorldEvent.amount * 1.5f);
                        }
                    }

                    return e;
                }),

            ["LoanShark"] = new (
                "Loan Shark",
                "<b><u>On enter:</u></b> Gain $5.\n<b><u>End turn here:</u></b> Lose $7.",
                TileSetEnum.Green,
                true,
                Rarity.Common,
                TileType.Good,
                (e, card, context) => e,
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>>
                {
                    [TriggerEventTime.Land] = (context) =>
                    {
                        return new List<AbstractWorldEvent>
                        {
                            new GainMoneyWorldEvent(5),
                        };
                    },
                    [TriggerEventTime.EndTurn] = (context) =>
                    {
                        return new List<AbstractWorldEvent>
                        {
                            new GainMoneyWorldEvent(-7),
                        };
                    }
                },
                icon: "loanshark"),

            // ["HouseEdge"] = new (
            //     "House Edge",
            //     "When playing a card here, 75% chance to play it twice, 25% to not play.",
            //     HexColorUtility.HexToColor("#27AE60"),
            //     true,
            //     Rarity.Common,
            //     TileType.Good,
            //     (e, card) => e,
            //     new SerializedDictionary<TriggerEventTime, Func<List<AbstractWorldEvent>>>
            //     {
            //         [TriggerEventTime.Land] = () =>
            //         {
            //             if ()
            //         },
            //         [TriggerEventTime.EndTurn] = () =>
            //         {
            //             return new List<AbstractWorldEvent>
            //             {
            //                 new GainMoneyWorldEvent(-7),
            //             };
            //         }
            //     },
            //     "houseedge"),
            ["RecklessStrike"] = new (
                "Reckless Strike",
                "<b><u>Played cards:</u></b> Deal double <sprite name=\"damage4\">. You cannot gain <sprite name=\"shield\">.",
                TileSetEnum.Red,
                true,
                Rarity.Common,
                TileType.Good,
                (e, card, context) =>
                {
                    foreach (AbstractWorldEvent worldEvent in e)
                    {
                        if (worldEvent is AttackWorldEvent attackWorldEvent)
                        {
                            attackWorldEvent.amount *= 2;
                        }

                        if (worldEvent is ShieldWorldEvent shieldWorldEvent)
                        {
                            shieldWorldEvent.amount = 0;
                        }
                    }

                    return e;
                },
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>>
                {},
                icon: "recklessstrike"),
            ["Overcharge"] = new (
                "Overcharge",
                "<b><u>On enter:</u></b> Gain 2 <sprite name=\"energyicon\">.\n<b><u>End turn here:</u></b> Take <sprite name=\"damage4\"> equal to 5x current <sprite name=\"energyicon\">.",
                TileSetEnum.Green,
                true,
                Rarity.Common,
                TileType.Good,
                (e, card, context) => e,
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>>
                {
                    [TriggerEventTime.Land] = (context) =>
                    {
                        return new List<AbstractWorldEvent>
                        {
                            new GainEnergyWorldEvent(2),
                        };
                    },
                    [TriggerEventTime.EndTurn] = (context) =>
                    {
                        return new List<AbstractWorldEvent>
                        {
                            new DamageSelfWorldEvent(RunInfo.Instance.CurrentEnergy * 5)
                        };
                    }
                },
                icon: "overcharge"),

            // Placed by board maps. HexGridManager keeps walls off the walkable board.
            [HexGridManager.WallTileId] = new (
                "Wall",
                "Blocks movement and line of sight.",
                TileSetEnum.System,
                false,
                Rarity.Common,
                TileType.Neutral,
                (e, card, context) => e,
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>>()),

            ["basic"] = new (
                "Basic",
                "No effect.",
                TileSetEnum.Unchanged,
                false,
                Rarity.Common,
                TileType.Good,
                (e, card, context) => e,
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>>()),

            ["start"] = new (
                "Start",
                "Starting tile.",
                TileSetEnum.System,
                false,
                Rarity.Common,
                TileType.Good,
                (e, card, context) => e,
                new SerializedDictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>>(),
                icon: "House"
                ),



        };

        public static IEnumerable<TileEntry> GetTilesByType(TileType tileType)
        {
            return tiles.Values.Where(tile => tile.tileType == tileType);
        }

        private static List<AbstractWorldEvent> CopyEventsForRepeat(List<AbstractWorldEvent> events)
        {
            return events.Select(CopyEventForRepeat).ToList();
        }

        private static AbstractWorldEvent CopyEventForRepeat(AbstractWorldEvent worldEvent)
        {
            switch (worldEvent)
            {
                case AttackWorldEvent attackWorldEvent:
                    return attackWorldEvent.Copy();
                case ApplyStatusToEntityWorldEvent applyStatusEvent:
                    return CopyPreviewSource(
                        new ApplyStatusToEntityWorldEvent(applyStatusEvent.target, applyStatusEvent.status),
                        applyStatusEvent);
                case PushEntityAwayWorldEvent pushEvent:
                    return pushEvent.Copy();
                default:
                    return worldEvent;
            }
        }

        private static T CopyPreviewSource<T>(T copy, AbstractWorldEvent original) where T : AbstractWorldEvent
        {
            copy.PreviewSourceActionIndex = original.PreviewSourceActionIndex;
            return copy;
        }

    }
}
