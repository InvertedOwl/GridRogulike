# Code Cleanup — December 2026

What changed in the December 2026 cleanup, why, and how the code is laid out now. Everything is on `main`, from `88680b0` (the Volley card) to `380c5b0` (states moved to feature folders).

> **Playtested and confirmed working** after the refactor. Both assemblies were also compiled outside Unity after every step. The [playtest checklist](#playtest-checklist) below is kept for future regression passes.

---

## At a glance

| File | Before | After | What it does now |
|:--|--:|--:|:--|
| `Combat/PlayingState.cs` | 3,130 | 1,376 | Runs the fight; owns 12 helpers in `Combat/` |
| `Cards/CardMonobehaviour.cs` | 1,572 | 844 | Card display and click flow; drag and event building moved out |
| `Grid/HexClickPlayerController.cs` | 995 | 458 | Board clicks and hovers; tile visuals moved out |
| `Cards/Deck/Deck.cs` | 991 | 752 | Cleaned in place |
| `Entities/AbstractEntity.cs` | 952 | 537 | Stats, statuses, animation; intent preview and move effect moved out |
| `Map/MapState.cs` | 621 | 327 | Map navigation; generation moved out |

The split style: self-contained systems become **plain C# helper classes** owned by the original MonoBehaviour. Inspector fields stay on the MonoBehaviour and are passed into the helper, so every scene and prefab keeps its values. Helpers are created lazily the first time they're used.

### Commits

| Commit | Change |
|:--|:--|
| `88680b0` | Volley card: every turret fires now |
| `e0c1c96` | Stop tracking Rider `.idea` folders |
| `93e50e1` | Delete tracked crash-recovery scenes |
| `33b124d` | Delete the `MovementPrototype` project |
| `edf8fce` | Delete unused duplicate assets; ignore `_Recovery` |
| `fe7d247` | Sort loose scripts into topic folders |
| `41b0574` | Split `PlayingState` into combat helpers |
| `93f09a5` | Split `HexClickPlayerController` |
| `c8a1ffd` | Remove the dead manual-attack queue; split `CardMonobehaviour` |
| `4681597` | Clean up `Deck` |
| `1629a64` | Split `AbstractEntity` |
| `9cb58e5` | Move map generation into `MapGenerator` |
| `6a900f9` | Fix: the last played card now goes to its pile right away |
| `380c5b0` | Move each game state into its feature's folder |

---

## Volley card (turret trigger)

A new card, **Volley** (Common, cost 1, no target to pick): every turret fires now, as an extra shot on top of its own turn.

- `Cards/Actions/TriggerTurretsAction.cs` makes a `TriggerAlliesWorldEvent("Turret")`.
- `WorldEvents/TriggerAlliesWorldEvent.cs` calls `PlayingState.TriggerAllies(name)`.
- `PlayingState.TriggerAllies` queues every living ally spawned from that enemies database entry and runs them one at a time: each plans against the board as it is, takes its turn (the camera follows it), then plans its real turn again. Player input is locked until they're done, and the fight ends if they kill the last enemy.
- `NonPlayerEntity.EntryName` records which database entry an entity came from (set in `EnemyRig.Apply`), which is how the card finds turrets.

---

## Filesystem

- **IDE files:** the four tracked `.idea` folders are untracked and `.idea/` is ignored at any depth. They stay on disk.
- **Crash-recovery scenes:** the 14 tracked scenes in `Assets/_Recovery` are deleted and the folder is ignored. 16 older untracked ones (19 MB) are still on disk.
- **`MovementPrototype/`:** deleted (a near-empty 2D Unity project at the repo root).
- **Unused duplicate assets:** each checked by GUID first, so nothing referenced them:
  - Block's unused wall `PlaceBattleTileRule`. The PrimedAttack copy `BlockBrain` actually uses was named `PlaceBattleTileRule 1`; it now has the plain name (same GUID, so the brain still points at it).
  - Flyer's orphan `TargetDistanceCondition 1`, and `InverseBlackRadialGradient 1.mat`.
  - `Infantry_Turret_SWB.webp` (the `.png` is the imported sprite).
  - The Tilemap palette and its six `Hexagon Flat Top` tiles (no scene uses Unity Tilemaps). `HexagonFlatTop.png` stays.
- **Script folders:** nothing is loose at the root of `Assets/Scripts` any more, and `Util/` only keeps generic helpers. Every `.meta` moved with its script.

```
Assets/Scripts/
  Background/      SpawnBG, BGTile
  Camera/          ZoomCamera, LerpCameraSize, FaceCamera*, ArrowKeysRotate
  Cards/           (+ CardDrag, CardWorldEventBuilder)
  Core/            RunInfo, RandomState, GameSettings, BattleStats, RunPreloader, StaticResetManager, GravitySettings
  Debug/           (+ DebugStats)
  Entities/        (+ EyesFollowMouse, EntityIntentPreview, EntityMoveFx)
  FX/              FXManager, FXLibrary, ScreenShake, RandomPitchSound, InitVelocity, DieAfterSeconds, SetGravityFromAnimationSpeed
  Grid/            (+ TileHover, TileHighlights)
  Campfire/        CampfireState
  Combat/          PlayingState and its helpers (below), EncounterResultState, EncounterResult
  Events/          EventState
  Map/             (+ MapGenerator, MapState)
  RunEnd/          GameOverState, GameFinishState
  Shop/            ShopState
  StateManager/    GameState, GameStateManager (the state machine only)
  Types/Passives/  (+ EnvironmentManager)
  WorldEvents/     every event (was Cards/CardEvents; see "Card events are world events")
  UI/              ButtonHoverScale, SideCardManager, MoveWithMouse
    Arrows/        SpriteArrowManager, SpriteArrowController, ArrowController, ArrowUI
    HUD/           health/shield text, battery, turns left, turn indicator, power shelf
    InfoPanels/    InfoPanelManager, InfoData, InfoEntry, AddTilesAsPanels, EnvironMonobehavior
    Menus/         main/pause/settings menus and settings pages, AreYouSure, Cursor
  Util/            GOList, OrderedSet, HexColorUtility, HoverStateInvalidator, RendererSortingOrder
    Animation/     Ease*, Lerp*, Pulse*, ScaleWithSin, WakeShrink
```

`DiagramHelper` and `HexClickRelay` were deleted: both were empty and unused.

### Where the game states live

`StateManager/` holds only the state machine (`GameState`, `GameStateManager`). Each state sits with its feature (`380c5b0`):

| State | Folder |
|:--|:--|
| `PlayingState`, `EncounterResultState` (plus `EncounterResult`) | `Combat/` |
| `MapState` | `Map/` |
| `ShopState` | `Shop/` |
| `CampfireState` | `Campfire/` |
| `EventState` | `Events/` |
| `GameOverState`, `GameFinishState` | `RunEnd/` |

Namespaces didn't change: the states are still `StateManager.*` and the fight helpers `StateManager.Combat.*`. Only the files moved, so type names stay the same for older saves (which record the current state by its full type name), scene button wiring, and other code. Rider may hint that these namespaces don't match their folders.

When moving a script while the Unity editor is open, move its `.meta` in the same step. Otherwise Unity can give the script a new GUID first, and every scene or prefab using it loses the component. (It happened to `GameFinishState` during this move and was put back.)

---

## PlayingState and `Combat/`

`PlayingState` now runs the fight itself: entering and leaving, the turn loop and phases, ending the fight, spawning, and the board/entity queries the rest of the game calls (`GetEntities`, `EntitiesOnHex`, `MoveEntity`, `SwapEntities`, `DamageEntities`, ...). Everything self-contained lives in a helper:

| Helper | Lines | Owns | Reached through |
|:--|--:|:--|:--|
| `CombatCamera` | 258 | Camera follow, zoom-out blend, the selection circle under the followed entity | `playingState.CombatCamera` |
| `TurnOrder` | 141 | Who acts when (player, then allies, then the rest), advancing turns, skipping neutrals | private |
| `EnemyPlanner` | 184 | Planning non-player turns and showing intents; replanning after moves and spawns | private |
| `BattleTileTracker` | 225 | Battle tiles: placing, triggering on landing, removing, saving | `playingState.BattleTiles` |
| `TileCountdowns` | 172 | Countdown tiles: ticking each player turn, exploding, saving | private |
| `TileTriggerTracker` | 130 | Tile events on turn start/end and landing; once-per-turn/combat limits; dimming used tiles | `playingState.TileTriggers` |
| `PlayerTurnRestrictions` | 149 | Movement blocks, card-play restrictions, moves this turn | `playingState.PlayerRestrictions` |
| `SpawnPlacement` | 140 | Choosing the player's and enemies' start tiles | used in `SetupEntities` |
| `EntitySpawner` | 105 | Creating entities from enemies database entries | private |
| `EnemyScaling` | 70 | Enemy health and damage growth per map layer | `playingState.EnemyScaling` |
| `AutoEndTurn` | 90 | The auto end turn setting | private |
| `FightOutcome` | 12 | `Ongoing`, `PlayerWon`, `EnemyWon` (replaces the `"none"`/`"player"`/`"enemy"` strings) | `playingState.GetFightOutcome()` |

How the helpers are created (they read the inspector fields that stay on `PlayingState`):

```csharp
public CombatCamera CombatCamera => _combatCamera ??= new CombatCamera(
    cameraFollowRig, zoomCamera, cameraFollowSpeed, cameraResetDuration, () => player);
public BattleTileTracker BattleTiles => _battleTiles ??= new BattleTileTracker(this);
public PlayerTurnRestrictions PlayerRestrictions => _playerRestrictions ??= new PlayerTurnRestrictions(this);
```

The fight's flow now reads top to bottom:

```
Enter
  BuildBoard                      board from the encounter's map and seed
  TileCountdowns.Restore          from the save, or fresh
  ResetCombatTriggersAndRestrictions
  SetupEntities                   SpawnPlacement -> Spawner.SpawnEncounter -> EnemyScaling.ApplyHealth
  BattleTiles.Restore
  TurnOrder.Rebuild
  StartEntityTurn

StartEntityTurn
  TurnOrder.TryAdvance            next entity that takes turns
  CombatCamera.Follow(entity)
  move phase (player) or enemy phase
  entity.StartTurn()
  player: EnemyPlanner.PrePlanAll        others: TakeNonPlayerTurn coroutine

SetTurnPhase(Card)                EnemyPlanner.PlanAll, so intents show once the player has moved
PlayerEndTurn -> EntityEndTurn    TileCountdowns.Tick, RemoveDeadEntities, StartEntityTurn
```

Other changes in `PlayingState`:
- The two `MoveEntity` overloads and `SwapEntities` share one move path, and record a player move (count, landing on battle tiles and tile events, stats) in one place.
- `PlayerWalkDistances(from)` is the one "steps for the player walking around everyone" map. `HexClickPlayerController` and `AutoEndTurn` use it instead of their own copies.
- `RefreshTileIcon` picks a tile's icon in one place: battle tile, else countdown, else the tile type's own.
- `Exit` unregisters all four hex callbacks `Enter` registers (it used to unregister one).

---

## HexClickPlayerController and `TileHighlights`

The controller routes board clicks and hovers: walking, picking a card's target, and playing a previewed attack card.

`Grid/TileHighlights.cs` (171 lines) draws the tile markers: the red attack glow, the particles on walkable tiles, and the step count on the hovered tile. The controller keeps `ClearAttackGlow`, `UpdateMovableParticles` and `ClearMovableParticles` as its public entry points.

- The walk (`WalkPlayer`) no longer throws, which used to leave input locked, if the player ends up off the distance map.
- It no longer writes every tile's distance into the hidden `Debug` label on each click (that label's renderer is disabled).

---

## CardMonobehaviour, `CardDrag` and `CardWorldEventBuilder`

`CardMonobehaviour` keeps the card's display (text, diagram, range band, card status, condition glow, hover) and its select/play flow.

| Helper | Lines | Owns |
|:--|--:|:--|
| `Cards/CardDrag.cs` | 189 | Dragging a hand card to play it: following the pointer with slowdown, the play line, a short drag counting as a click |
| `Cards/CardWorldEventBuilder.cs` | 177 | Building the card's events, modifiers applied: `ForPlay`, `ForTargetPreview`, `ForRestrictionCheck`, `ActionPreviews` (card text numbers) |

- `CanPlayNow()` (affordable, card phase, rules allow it) replaces six copies of that check, and is public so `Deck` uses the same rule.
- `CurrentCost` is public (cost override, else the card's cost).
- One `PlayCard(selection)` pays, counts, resolves and marks the card played.
- Passive-spawning and power actions share one rule-panel path in `CreateActionTexts`.
- Old action text objects are now cleared from the `types` list when a card is reset, instead of piling up as destroyed references.

---

## Deck

- Removed the hand-layout signature system. The hand is laid out every frame anyway, so that signature was computed and never used. The playability signature stays, since it does save rechecking play restrictions.
- `MoveToHand` is shared by `DrawCard` and the draw loop. `SetInactive` walks all piles once. `StaysInHandOnDiscard` is shared by the discard paths, so a random discard runs a card's `OnDiscard` hook once instead of twice.
- `HasPlayableCard()` is new: `AutoEndTurn` uses it instead of its own copy of the rules.
- `DestroyCard` matches card objects by id, which also covers temporary cards that were never added to the deck list.
- Layout is `LayOutHand` plus `SendPileTo`. The piles now move to their spots even when the hand is empty (`6a900f9`). Before, playing your last card left it sitting in the hand area until the next hand was drawn.

---

## AbstractEntity, `EntityIntentPreview` and `EntityMoveFx`

| Helper | Lines | Owns |
|:--|--:|:--|
| `Entities/EntityIntentPreview.cs` | 188 | The arrows and tile warnings for an entity's planned actions, and when they're visible |
| `Entities/EntityMoveFx.cs` | 111 | The burst left behind when an entity moves a tile |

`AbstractEntity` keeps `HandleNextTurnActions`, `ClearNextTurnActionPreviews` and `ClearNextTurnActionPreviewForAction` as the public entry points to the preview.

- The five "run a hook on every status" loops share `ForEachStatus`.
- `TryGetBodyRenderer` (Spine character, else the enemy sprite) serves both the arrow origin and the move effect's draw order.
- One `IsMouseOver` raycast (3D, then 2D) is used for both the entity and a hex.

---

## MapState and `MapGenerator`

`Map/MapGenerator.cs` (238 lines) builds the map: `BuildLayer` for each layer, then `ConnectLayers` for each pair. The three "nearest node by height with room" searches share `NearestByHeight`, and the node-type rules are one check.

Every draw from the map random happens in the same order and under the same conditions as before. One subtle case: the shop node still rolls a node type before the shop replaces it. So **a seed makes the same map as before.**

`MapState` keeps entering, saving, clicking nodes and scrolling. Its `mapRandom` field is private now (`_mapRandom`); it was reset at the start of every run anyway, so nothing set in the scene was used.

---

## Card events are world events

Cards aren't the only thing that make events: enemies, allies, tiles, battle tiles, statuses and crystals do too. So "card event" is now **world event** everywhere:

- The folder `Cards/CardEvents/` is now the top-level `WorldEvents/`, and the namespace `Cards.CardEvents` is now `WorldEvents`.
- Every event class ends in `WorldEvent`: `AttackCardEvent` became `AttackWorldEvent`, `MoveCardEvent` became `MoveWorldEvent`, and so on. Events that act on a card keep "Card": `DrawCardWorldEvent`, `DiscardCardWorldEvent`, `ScrapCardWorldEvent`, `DestroyCardWorldEvent`, `EditCardWorldEvent`, `GainRandomCardWorldEvent`. The three that only ended in `Event` got the suffix too: `SpawnPassiveWorldEvent`, `AddGeneratedEventCardRestrictionWorldEvent`, `AddMoveBeforeCardRestrictionWorldEvent`.
- Renamed types:

  | Old | New |
  |:--|:--|
  | `AbstractCardEvent` | `AbstractWorldEvent` |
  | `CardEventPipeline` | `WorldEventPipeline` |
  | `CardEventContext` | `WorldEventContext` |
  | `CardEventResult` | `WorldEventResult` |
  | `CardEventPreviewSnapshot` | `WorldEventPreviewSnapshot` |
  | `RestrictedCardEventKind` | `RestrictedWorldEventKind` |
  | `CardEventBuilder` | `CardWorldEventBuilder` |

- Variables and comments follow (`cardEvent` is now `worldEvent`). Nothing outside the code refers to these names (no scene, prefab, asset or save file), so the rename can't break saved data.

Card-text names stay as they are: `CardActionPreview` and `CardPreviewKeys` describe a card's text, not the events. `NotifyCardResolved` and `OnCardResolved` also still say "card", though they run after enemy actions too.

---

## World events take time

Events now set the pace of a fight, instead of fixed waits in the enemy code. In a fight, everything that resolves events goes through `PlayingState.EventRunner` (`WorldEvents/WorldEventRunner.cs`): card plays, enemy and ally turns, tile and battle tile triggers, powers, and queued next-turn actions. `WorldEventPipeline.ActivateResolved` hands its events to the runner during a fight, and lands them at once outside one.

- **How long an event takes:** `AbstractWorldEvent.DurationSeconds`, in seconds at animation speed 1. Events you watch on the board (attacks, moves, pushes, swaps, teleports, spawns, battle tiles, shield, heals, self-damage, statuses, crystal bursts) take one beat, `WorldEventTiming.BeatSeconds` (1/3 s, what an enemy action used to wait). Card, energy, step, money and restriction events take no time. The animation speed setting scales it.
- **What lands together:** the events of one action (same `PreviewSourceActionIndex`) land at once, and the next action waits for the longest of them. A card with two attack actions waits a beat between them; one action that hits three enemies hits them together. Enemies land each planned action on its own, beams in a row together per direction, and an area attack's tiles together, as before.
- **Reactions go next:** something an event sets off while it lands (a crystal bursting, a tile the player is pushed onto) goes right after it, before the rest of the play. A reaction that passes the play's context joins the play, so statuses that wait for the play to end (Mark) see the whole chain as one play.
- **Plays go in order.** A play started while others resolve waits its turn. `IsResolvingEvents` is true until everything has landed. Until then the player can't move, play cards, redraw, or end the turn (an end turn press goes through once the events land), and the hand keeps its look instead of dimming.
- **Turns wait for events.** A turn starts after the last one's end-of-turn effects land. An enemy acts after its start-of-turn effects land (an ally plans again if they ran), and its turn ends after its own events and their reactions. The 0.25 s pauses around an enemy turn stay: they're for the camera.
- **Crystal bursts** are `CrystalBurstWorldEvent`s now: a burst lands a beat after the hit that set it off, so a chain goes off one crystal at a time. "Once per play" is tracked per play, since plays can now overlap.
- **"If it defeated an enemy" follow-ups** land with the conditional event, as part of its action.

The enemy behaviors' `GetActionDelay`, `ExecuteActionWithDefaultDelay` and `TryExecuteActionWithoutDelay` are gone. `AbstractEntityBehavior.ResolveActionsTogether` lands a set of actions as one play; `EnemyBrainBehavior` overrides `CanStillExecute` to check its planned actions and events as they land.

## Removed code

- **The manual-attack queue** (unreachable since the target-system rewrite in `a184d4b`: nothing called `BeginManualAttackTargeting`):
  - `HexClickPlayerController.BeginCardAttack`, `ToAttack`, `isAttacking`, and the aiming and attack-resolution code
  - `CardMonobehaviour.BeginManualAttackTargeting`, `TryStartManualAttackPlay`, the second `PlayCard`, and the manual-attack follow-up events
  - Every targeted card uses the pick-a-target flow.
- **PlayingState:**
  - `PlayerEndPhase`, empty `SetupUI`, and an enemy-count loop whose only output was a misleading "Not enough spawn spots" log
  - unused fields `TurnIndicator`, `gameUI`, `StepsLeftObject`
  - commented-out phase code and debug logs
- **CardMonobehaviour:** `GetUIBounds`, `RotateArrow`, `UpdateBuff`, `IsPointerOver`, an empty hover branch, and unused `actionText` and `modifierBG` fields.
- **Deck:** `MarkHandLayoutDirty`, `_removingPlayed`, `ScrapHand` (which would have thrown if called), and `GetRandomHandCardId`.
- **AbstractEntity:** unused `CalculateDistanceMap`, a stray `UnityEngine.AdaptivePerformance` import, and per-damage, per-status and per-turn debug logs.
- **MapState:** unused `SetMapState`, and duplicate "Map generated" logs.

---

## Renamed and moved APIs

| Old | New |
|:--|:--|
| `playingState.CheckForFinish() == "player"` | `playingState.GetFightOutcome() == FightOutcome.PlayerWon` |
| `TryGetCameraAnchorWorldPosition` | `CombatCamera.TryGetAnchorWorldPosition` |
| `TryPlaceBattleTile`, `CanPlaceBattleTile`, `HasBattleTile`, `TryGetBattleTile`, `RemoveBattleTile`, `RemoveBattleTilesOwnedBy`, `ClearBattleTiles` | `BattleTiles.TryPlace`, `.CanPlace`, `.Has`, `.TryGet`, `.Remove`, `.RemoveOwnedBy`, `.Clear` |
| `CanTriggerTile`, `MarkTileTriggered` | `TileTriggers.CanTrigger`, `.MarkTriggered` |
| `TriggerPlayerTileStart`, `TriggerPlayerTileEnd` | `TileTriggers.TriggerPlayerTile(position, entity, TriggerEventTime.StartTurn / .EndTurn)` |
| `ResetTurnTileTriggers` | `ResetForPlayerTurn` |
| `BlockPlayerMovementForTurn`, `BlockPlayerMovementForCombat` | `PlayerRestrictions.BlockMovementForTurn`, `.BlockMovementForCombat` |
| `AddTemporaryCardPlayRestriction`, `AddCombatCardPlayRestriction` | `PlayerRestrictions.AddTemporary`, `.AddForCombat` |
| `GetActiveCardPlayRestrictions`, `GetCardPlayRestrictionSignature` | `PlayerRestrictions.GetActive`, `.GetSignature` |
| `IsPlayerMovementBlocked`, `PlayerMovesThisTurn` | `PlayerRestrictions.MovementBlocked`, `.PlayerMovesThisTurn` |
| `ApplyEnemyDamageScaling` | `EnemyScaling.ApplyDamage` |
| `HexClickPlayerController.ClearPendingAttacks` | `ClearPendingCardActions` |
| `HexClickPlayerController.ClearToAttackEmitters` | `ClearAttackGlow` |
| `BeginNonManualAttackPreview`, `ClearPendingNonManualAttackPreview` | `BeginAttackPreview`, `ClearPendingAttackPreview` |
| `HexClickPlayerController.CalculateDistanceMap` | `PlayingState.PlayerWalkDistances(from)` |
| `CardMonobehaviour.TryPlayNonManualAttackPreview` | `TryPlayPreviewedAttack` |
| `CardMonobehaviour.IsResolvingManualAttack` | `IsWaitingForTarget` |
| `AbstractEntity.IsMouseHoveringThisEntity` | `IsMouseOverEntity` |

Kept on purpose:
- Every serialized field name, apart from the unused fields listed above, so scene and prefab values carry over.
- The two methods buttons call by name from scenes: `PlayingState.PlayerEndTurn` and `Deck.DiscardButton`.

---

## Behavior changes

All of these are fixes; everything else is meant to behave exactly as before.

- The last card played goes to its pile right away instead of waiting for the next draw.
- The player's walk can't leave input locked by throwing partway.
- A random discard runs `OnDiscard` once (the only hook today, Sticky, has no side effects).
- `Deck` judges playability with the card's own `CanPlayNow`. Before, it rounded cost overrides down, so a fractional override could look playable and then fail.
- Leaving a fight unregisters all of its hex callbacks.
- `DestroyCard` also removes temporary card objects.
- Enemy attack warnings on the board stay until each attack lands. Before, locking input as the player ended their turn hid every warning for the whole enemy phase (`HexPreviewHandler.DisablePreview`, now removed), and an enemy moving on its own turn wiped its own warnings as if it had been pushed.

---

## Playtest checklist

All of this was playtested after the refactor and works. It's worth running through again after big changes to these files:

- [ ] Edit-mode tests (Test Runner)
- [ ] A full fight: moving, playing cards by click and by drag, picking targets, area previews, end turn
- [ ] Auto end turn on: the move phase ends when you can't move, and the turn ends when nothing is playable
- [ ] Your last played card flies to the discard pile
- [ ] Enemy intents and arrows, including after pushes and swaps; ally (turret) plans only show on hover
- [ ] Deploy a turret, then play Volley
- [ ] Battle tiles (Block enemy), countdown tiles, and once-per-turn/once-per-combat tiles dimming
- [ ] Movement blocks and card restrictions (Haste, move-before-cards, block movement cards)
- [ ] Winning, losing, and running out of turns
- [ ] Save and quit mid-fight, then continue: board, countdowns and battle tiles come back
- [ ] New run with a fixed seed: the map matches what that seed made before
- [ ] Shop, campfire and events from the map
