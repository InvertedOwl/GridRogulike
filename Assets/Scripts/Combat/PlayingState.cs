using System.Collections;
using System.Collections.Generic;
using System.Linq;
using WorldEvents;
using Entities;
using Entities.Enemies;
using Grid;
using Passives;
using ScriptableObjects;
using Serializer;
using StateManager.Combat;
using Types.Passives;
using Types.Statuses;
using Types.Tiles;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Util;

namespace StateManager
{
    /// <summary>
    /// A fight: sets up the board and entities from the encounter, runs the turns, and ends the fight when one
    /// side wins. Self-contained systems live in helpers it owns (see the StateManager.Combat namespace).
    /// </summary>
    public class PlayingState : GameState
    {
        public enum TurnPhase
        {
            None,
            Move,
            Card,
            Enemy
        }

        // How far the hand slides down while the move phase is active.
        public const float MovePhaseHandDrop = 100f;
        // How far entities slide down off screen between fights.
        private const float EntitySlideDistance = 750f;

        public static int RewardMoney;
        public static EncounterData encounterData;
        public static int MapProgressLayer;
        public static int MapProgressLayerCount = 1;

        public readonly List<AbstractEntity> entities = new();
        public Player player;
        public EnemiesData enemiesData;

        public Button EndTurnButton;
        public Button RedrawButton;
        public GameObject handLocation;
        public TurnsLeftManager TurnsLeftManager;
        public EaseColor borderColor;
        public Color defaultColor;
        public Color moveColor;
        public GOList GoList;
        public TurnIndicatorManager turnIndicatorManager;
        public EaseScale playingUI;
        public EasePosition playingHealth;

        [Header("Turn Phase Events")]
        public UnityEvent MovePhaseActivatedEvent;
        public UnityEvent CardPhaseActivatedEvent;
        public UnityEvent EnemyTurnPhaseActivatedEvent;

        [SerializeField] private float deadEnemyCleanupScaleDuration = 0.2f;
        [SerializeField] private float disabledTileOpacity = 0.6f;

        [Header("Timed Spawns")]
        [Tooltip("How long the camera takes to get to a timed spawn's tile before it appears.")]
        [SerializeField, Min(0f)] private float timedSpawnPanSeconds = 0.45f;
        [Tooltip("How long the camera stays on a timed spawn after it appears, before moving on.")]
        [SerializeField, Min(0f)] private float timedSpawnHoldSeconds = 0.4f;
        [Tooltip("How long a timed spawn takes to grow in. It overshoots its size a little and settles, so it pops.")]
        [SerializeField, Min(0f)] private float timedSpawnGrowSeconds = 0.35f;
        [Tooltip("Effect played on a timed spawn's tile as it appears. Leave empty for none.")]
        [SerializeField, FXKey] private string timedSpawnEffect;

        [Header("Camera Follow")]
        [SerializeField] private Transform cameraFollowRig;
        [SerializeField, Min(0f)] private float cameraFollowSpeed = 5f;
        [SerializeField, Min(0f)] private float cameraResetDuration = 0.5f;
        [Tooltip("How quickly the camera catches up to a right-drag pan. Higher is snappier; 0 sticks to the mouse.")]
        [SerializeField, Min(0f)] private float cameraPanSmoothSpeed = 12f;
        [Tooltip("Zooming out on this camera blends the focus from the followed entity to hex (0, 0). Found automatically if empty.")]
        [SerializeField] private ZoomCamera zoomCamera;

        [Header("Phases")]
        [SerializeField] private EasePosition YourTurn;
        [SerializeField] private EasePosition EnemyTurn;
        [SerializeField] private EasePosition MovePhase;
        [SerializeField] private EasePosition CardPhase;

        [Header("Enemy Scaling")]
        [Min(0)]
        [SerializeField] private int enemyScalingStartLayer = 1;
        [Min(0f)]
        [SerializeField] private float enemyHealthScalePerMapLayer = 0.15f;
        [Min(0f)]
        [SerializeField] private float enemyDamageScalePerMapLayer = 0.1f;
        [Tooltip("Share of their health the enemies in the run's first fight start with, in place of map layer scaling.")]
        [Range(0.05f, 1f)]
        [SerializeField] private float firstBattleEnemyHealth = 0.5f;

        [Header("Default Board (encounters without maps)")]
        [SerializeField] private int initialMapRadius = 2;
        [SerializeField] private string generatedTileType = "basic";
        [SerializeField, Min(0.001f)] private float tileHeightNoiseScale = 0.001f;

        private RandomState random;
        private HexGridManager _grid;
        private GeneratedBoard _board;
        private bool _allowUserInput = true;
        private Coroutine _finishCoroutine;
        private RunInfo _subscribedRunInfo;
        // Allies a card told to take an extra turn now (see TriggerAllies), and the routine running them.
        private readonly Queue<NonPlayerEntity> _alliesToTrigger = new();
        private Coroutine _triggerAlliesCoroutine;
        // An entity's turn has ended and the next starts once its end-of-turn events have landed.
        private bool _endingTurn;
        // The player pressed end turn while events were landing; it goes through once they have.
        private bool _endTurnQueued;

        private CombatCamera _combatCamera;
        private TurnOrder _turnOrder;
        private EnemyPlanner _enemyPlanner;
        private BattleTileTracker _battleTiles;
        private TileCountdowns _tileCountdowns;
        private TimedSpawns _timedSpawns;
        private TileTriggerTracker _tileTriggers;
        private PlayerTurnRestrictions _playerRestrictions;
        private EnemyScaling _enemyScaling;
        private EntitySpawner _spawner;
        private AutoEndTurn _autoEndTurn;
        private CrystalBursts _crystals;
        private WorldEventRunner _eventRunner;

        public CombatCamera CombatCamera => _combatCamera ??= new CombatCamera(
            cameraFollowRig, zoomCamera, cameraFollowSpeed, cameraResetDuration, cameraPanSmoothSpeed, () => player);
        public BattleTileTracker BattleTiles => _battleTiles ??= new BattleTileTracker(this);
        public TileTriggerTracker TileTriggers => _tileTriggers ??= new TileTriggerTracker(disabledTileOpacity);
        public PlayerTurnRestrictions PlayerRestrictions => _playerRestrictions ??= new PlayerTurnRestrictions(this);
        public EnemyScaling EnemyScaling => _enemyScaling ??= new EnemyScaling(
            enemyScalingStartLayer, enemyHealthScalePerMapLayer, enemyDamageScalePerMapLayer, firstBattleEnemyHealth);
        public CrystalBursts Crystals => _crystals ??= new CrystalBursts(this);

        /// <summary>Lands the fight's world events over time (see <see cref="WorldEventRunner"/>).</summary>
        public WorldEventRunner EventRunner => _eventRunner ??= CreateEventRunner();

        /// <summary>Whether world events are still landing. The player can't act until they have.</summary>
        public bool IsResolvingEvents => _eventRunner != null && _eventRunner.IsBusy;

        private TurnOrder TurnOrder => _turnOrder ??= new TurnOrder(entities);
        private EnemyPlanner EnemyPlanner => _enemyPlanner ??= new EnemyPlanner(this, TurnOrder);
        private TileCountdowns TileCountdowns => _tileCountdowns ??= new TileCountdowns(this);
        private TimedSpawns TimedSpawns => _timedSpawns ??= new TimedSpawns();
        private EntitySpawner Spawner => _spawner ??= new EntitySpawner(
            enemiesData, GoList.GetValue("board_container").transform);
        private AutoEndTurn AutoEnd => _autoEndTurn ??= new AutoEndTurn(this);

        public bool AllowUserInput
        {
            get => _allowUserInput;
            set
            {
                _allowUserInput = value;
                Deck.Instance.SetInactive(!value, false);
                RefreshEndTurnButtonState();
                RedrawButton.interactable = value;
                Deck.Instance.UpdatePlayability();
            }
        }

        public AbstractEntity CurrentTurn => TurnOrder.Current;
        public TurnPhase CurrentTurnPhase { get; private set; } = TurnPhase.None;
        public bool IsMovePhaseActive => CurrentTurnPhase == TurnPhase.Move;
        public bool IsCardPhaseActive => CurrentTurnPhase == TurnPhase.Card;
        public bool IsEnemyTurnPhaseActive => CurrentTurnPhase == TurnPhase.Enemy;
        public bool CanPlayerMove => IsMovePhaseActive && AllowUserInput && IsPlayerTurnActive() && !IsResolvingEvents;
        // Events still landing don't stop the player playing cards: one played meanwhile waits in the CardQueue.
        public bool CanPlayerPlayCards => IsCardPhaseActive && AllowUserInput && IsPlayerTurnActive();

        /// <summary>Cards the player played while events were landing, each waiting to play once they have.</summary>
        public Cards.CardPlayQueue CardQueue { get; } = new Cards.CardPlayQueue();

        // Where the player started this fight.
        public Vector2Int PlayerStartPosition { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ResetStaticsOnLoad()
        {
            ResetStatics();
        }

        public new static void ResetStatics()
        {
            RewardMoney = 0;
            encounterData = null;
            MapProgressLayer = 0;
            MapProgressLayerCount = 1;
        }

        private void Start()
        {
            random = RunInfo.NewRandom("playing");
        }

        #region Entering and leaving a fight

        public override void Enter()
        {
            _finishCoroutine = null;
            _endingTurn = false;
            _endTurnQueued = false;
            EventRunner.Clear();
            CardQueue.Clear();
            PlayWindowInSound();
            playingHealth.targetLocation = Vector3.zero;
            BattleTiles.Reset();

            List<TileCountdownSaveData> savedCountdowns = null;
            List<BattleTileSaveData> savedBattleTiles = null;
            if (SaveData != null)
            {
                PlayingStateSaveData saveData = (PlayingStateSaveData)SaveData;
                encounterData = saveData.encounterData;
                RewardMoney = saveData.rewardMoney;
                MapProgressLayer = saveData.mapProgressLayer;
                MapProgressLayerCount = Mathf.Max(1, saveData.mapProgressLayerCount);
                savedCountdowns = saveData.tileCountdownStates;
                savedBattleTiles = saveData.battleTiles;
                SaveData = null;
            }

            random ??= RunInfo.NewRandom("playing");

            SlideEntities(EntitySlideDistance);
            Deck.Instance.UpdateDeck();
            _grid = HexGridManager.Instance;
            BuildBoard();
            TileCountdowns.Restore(savedCountdowns);
            ResetCombatTriggersAndRestrictions();
            SpawnEncounterEnvironmentPassives();
            ApplyBoardBackground();
            RunInfo.Instance.CurrentSteps = 0;
            SubscribeToRunInfoEvents();
            EnemyPlanner.Reset();
            TurnOrder.Reset();
            _alliesToTrigger.Clear();
            _triggerAlliesCoroutine = null;
            TimedSpawns.Start(encounterData?.timedSpawns);
            SetupEntities();
            BattleTiles.Restore(savedBattleTiles);
            TurnOrder.Rebuild();
            SetTileHovers(true);
            HideTileAttackMarkers();
            Deck.Instance.DiscardHand();
            TurnsLeftManager.ShowTurnsUntilNextSpawn(TimedSpawns.TurnsUntilNext);

            playingUI.SetScale(Vector3.one);
            turnIndicatorManager.Rebuild(entities, TurnOrder.Indices);
            StartCoroutine(ShowFirstTurnAfterFixedUpdate());
            StartEntityTurn();
            BattleStats.ResetStatsBattle();

            HexGridManager.Instance.RegisterHexClickCallback(HexClickPlayerController.StaticHexClickCallback);
            HexGridManager.Instance.RegisterHexHoverEnterCallback(HexClickPlayerController.StaticHexHoverOnCallback);
            HexGridManager.Instance.RegisterHexHoverExitCallback(HexClickPlayerController.StaticHexHoverOffCallback);
            HexGridManager.Instance.RegisterHexClickCallback(FocusCameraOnRightClick);
            CombatCamera.HideAllSelectionCircles();
            CombatCamera.Follow(player);

            foreach (AbstractEntity entity in entities)
            {
                StartCoroutine(PlaceOnTileAtEndOfFrame(entity));

                if (entity.entityType != EntityType.Player)
                    entity.Health = entity.initialHealth;
            }

            CombatCamera.Begin();
        }

        public override void Exit()
        {
            // Whatever hasn't landed yet is dropped with the fight, and so are cards still waiting to play.
            EventRunner.Clear();
            CardQueue.Clear();
            _endingTurn = false;
            _endTurnQueued = false;
            UnsubscribeFromRunInfoEvents();
            CombatCamera.End();
            CombatCamera.Follow(null);
            BattleTiles.Clear();
            // Drop the map's colors first, so clearing passives below returns the background to the normal
            // colors. The board itself is cleared at the end of Exit.
            HexGridManager.Instance?.SetColorScheme(null);
            SpawnBG.instance?.SetBoardColors(null);
            SpawnBG.instance?.SetTraceColor(null);
            PlayWindowOutSound();
            playingHealth.targetLocation = new Vector3(0, -600, 0);
            playingUI.SetScale(new Vector3(2, 2, 2));
            HidePhaseBanners();
            player.transform.SetParent(transform);

            EnvironmentManager.instance.ClearPassives();

            HexGridManager.Instance.UnregisterHexClickCallback(HexClickPlayerController.StaticHexClickCallback);
            HexGridManager.Instance.UnregisterHexHoverEnterCallback(HexClickPlayerController.StaticHexHoverOnCallback);
            HexGridManager.Instance.UnregisterHexHoverExitCallback(HexClickPlayerController.StaticHexHoverOffCallback);
            HexGridManager.Instance.UnregisterHexClickCallback(FocusCameraOnRightClick);

            player.Shield = 0;
            player.statusManager?.ClearStatuses();
            BattleStats.ResetStatsBattle();

            Deck.Instance.DiscardHand();
            DestroyNonPlayerEntities();
            RunInfo.Instance.CurrentEnergy = RunInfo.Instance.MaxEnergy;

            SetTileHovers(false);
            SlideEntities(-EntitySlideDistance);

            foreach (Vector2Int pos in HexGridManager.Instance._hexObjects.Keys)
                HexGridManager.Instance.GetWorldHexObject(pos).GetComponent<HexPreviewHandler>().ClearPreviewEvents();

            HexClickPlayerController.instance?.ClearMovableParticles();
            HexClickPlayerController.instance?.ClearPendingCardActions();

            // Last: the cleanup above still uses the tiles, and the player was moved off the board earlier in
            // Exit, so it isn't destroyed with them. The next fight builds its own board from its encounter.
            HexGridManager.Instance?.ClearBoard();
        }

        public override PlayingStateSaveData CaptureSaveData()
        {
            return new PlayingStateSaveData
            {
                encounterData = encounterData,
                rewardMoney = RewardMoney,
                mapProgressLayer = MapProgressLayer,
                mapProgressLayerCount = MapProgressLayerCount,
                tileCountdownStates = TileCountdowns.Capture(),
                battleTiles = BattleTiles.Capture()
            };
        }

        // The encounter owns the board: every fight rebuilds it from the encounter's map and seed, so a resumed
        // fight gets the same board it started with.
        private void BuildBoard()
        {
            int seed = encounterData != null ? encounterData.PerlinNoiseSeed : 0;
            _board = BoardGenerator.Generate(
                SelectEncounterBoard(seed),
                initialMapRadius,
                generatedTileType,
                seed,
                tileHeightNoiseScale);

            _grid.SetColorScheme(_board.Colors);
            _grid.SetBoard(_board.Tiles, _board.Heights, _board.Walls);
            SpawnBG.instance?.SetBoardColors(_board.Colors?.backgroundColors?.Select(color => (Color)color));
            // A map without custom colors leaves the traces their normal color.
            SpawnBG.instance?.SetTraceColor(_board.Colors != null ? (Color)_board.Colors.traceColor : (Color?)null);
        }

        private BoardMapData SelectEncounterBoard(int seed)
        {
            if (encounterData == null)
                return null;

            // Normally already picked in EncounterData.CreateRuntimeCopy. This only covers encounters that didn't
            // go through it.
            encounterData.SelectedBoard ??= encounterData.PickBoard(new RandomState(seed));
            return encounterData.SelectedBoard;
        }

        // Environment passives flip the background when they're added, and they already use the map's
        // background colors. With no passives, flip it here so the map's colors show.
        private void ApplyBoardBackground()
        {
            if (SpawnBG.instance == null || !SpawnBG.instance.HasBoardColors)
                return;

            if (EnvironmentManager.instance != null && EnvironmentManager.instance.GetPassiveEntries().Count > 0)
                return;

            SpawnBG.instance.SetColorAnimation();
        }

        private void SetupEntities()
        {
            entities.Clear();
            if (player.Health <= 0)
                player.Die();
            else
                entities.Add(player);

            List<Vector2Int> boardPositions = SpawnPlacement.OrderedBoardPositions(_grid);
            SpawnPlacement placement = new SpawnPlacement(_board, _grid, random);
            int enemyCount = encounterData.enemies.Count;

            player.positionRowCol = placement.ChoosePlayerSpawn(boardPositions, enemyCount);
            PlayerStartPosition = player.positionRowCol;
            List<Vector2Int> enemySpots = placement.ChooseEnemySpawns(boardPositions, player.positionRowCol, enemyCount);

            entities.AddRange(Spawner.SpawnEncounter(encounterData.enemies, enemySpots));
            EnemyScaling.ApplyHealth(entities);
            SpawnActivePassiveEntities();
            EnemyPlanner.Reset();
        }

        private void ResetCombatTriggersAndRestrictions()
        {
            TileTriggers.ResetForCombat();
            PlayerRestrictions.ResetForCombat();
        }

        /// <summary>Starts the player's turn with fresh tile triggers and no leftover turn restrictions.</summary>
        public void ResetForPlayerTurn()
        {
            TileTriggers.ResetForTurn();
            PlayerRestrictions.ResetForTurn();
        }

        private void SetTileHovers(bool active)
        {
            foreach (Transform tile in HexGridManager.Instance.grid.transform)
                tile.GetComponent<TileHover>().activeHover = active;
        }

        // Clears any attack previews left on the tiles.
        private void HideTileAttackMarkers()
        {
            foreach (Vector2Int pos in HexGridManager.Instance.GetAllGridPositions())
            {
                GOList list = HexGridManager.Instance.GetWorldHexObject(pos).GetComponent<GOList>();
                list.GetValue("Particles").SetActive(false);
                list.GetValue("Damage").SetActive(false);
            }
        }

        // Entities slide on from below as a fight starts, and back off it as it ends.
        private void SlideEntities(float offsetY)
        {
            PruneDestroyedEntities();
            foreach (AbstractEntity entity in entities)
            {
                if (entity != null && entity.TryGetComponent(out LerpPosition lerpPosition))
                    lerpPosition.targetLocation += new Vector3(0, offsetY);
            }
        }

        private void DestroyNonPlayerEntities()
        {
            PruneDestroyedEntities();
            foreach (AbstractEntity entity in entities.Where(entity => entity != player).ToList())
                Destroy(entity.gameObject);

            entities.RemoveAll(entity => entity != player);
        }

        private void PruneDestroyedEntities()
        {
            entities.RemoveAll(entity => entity == null);
        }

        private IEnumerator PlaceOnTileAtEndOfFrame(AbstractEntity entity)
        {
            yield return new WaitForEndOfFrame();
            entity.MoveEntity(entity.positionRowCol);
        }

        private IEnumerator ShowFirstTurnAfterFixedUpdate()
        {
            yield return new WaitForFixedUpdate();
            turnIndicatorManager.SetCurrentTurn(TurnOrder.Indices, entities, 0);
        }

        private void SubscribeToRunInfoEvents()
        {
            UnsubscribeFromRunInfoEvents();

            _subscribedRunInfo = RunInfo.Instance;
            if (_subscribedRunInfo != null)
                _subscribedRunInfo.CurrentStepsChanged += HandleCurrentStepsChanged;
        }

        private void UnsubscribeFromRunInfoEvents()
        {
            if (_subscribedRunInfo == null)
                return;

            _subscribedRunInfo.CurrentStepsChanged -= HandleCurrentStepsChanged;
            _subscribedRunInfo = null;
        }

        private void HandleCurrentStepsChanged(int previousSteps, int currentSteps)
        {
            if (!IsMovePhaseActive || !AllowUserInput)
                return;

            if (HexClickPlayerController.instance != null && !HexClickPlayerController.instance.isMoving)
                HexClickPlayerController.instance.UpdateMovableParticles(this);
        }

        #endregion

        #region Frame updates

        public void Update()
        {
            if (!GameStateManager.Instance.IsCurrent<PlayingState>())
                return;

            CombatCamera.UpdatePanInput();
            EnemyPlanner.RefreshQueuedIntents();

            if (GetFightOutcome() != FightOutcome.Ongoing)
            {
                CaptureFinish();
                return;
            }

            AutoEnd.Tick();
        }

        private void LateUpdate()
        {
            // Read the final position after movement, pushes, and swaps this frame.
            if (GameStateManager.Instance != null && GameStateManager.Instance.IsCurrent<PlayingState>())
                CombatCamera.RefreshSelectionCircle();

            CombatCamera.LateUpdate();
        }

        // Right-clicking an entity points the camera at it. A click only reaches here when the right button went
        // down and came up on the same tile; one that dragged the camera in between was a pan, not a click.
        private void FocusCameraOnRightClick(Vector2Int position, GameObject hex, PointerEventData.InputButton button)
        {
            if (button != PointerEventData.InputButton.Right || CombatCamera.RightPressPanned)
                return;

            if (EntitiesOnHex(position, out List<AbstractEntity> onHex))
                CombatCamera.Follow(onHex[0]);
        }

        #endregion

        #region Turn phases

        public bool IsPlayerTurnActive()
        {
            return TurnOrder.IsPlayerTurn();
        }

        public int GetTurnPhaseSignature()
        {
            return (int)CurrentTurnPhase;
        }

        public void ActivateMovePhase()
        {
            if (IsPlayerTurnActive())
                SetTurnPhase(TurnPhase.Move);
        }

        public void ActivateCardPhase()
        {
            if (IsPlayerTurnActive())
                SetTurnPhase(TurnPhase.Card);
        }

        private void SetTurnPhase(TurnPhase turnPhase, bool force = false)
        {
            if (!force && CurrentTurnPhase == turnPhase)
                return;

            CurrentTurnPhase = turnPhase;
            AutoEnd.ResetTimer();
            RefreshPhaseInputState();

            switch (turnPhase)
            {
                case TurnPhase.Move:
                    MovePhase.targetLocation = new Vector2(0, 0);
                    SlideHand(-MovePhaseHandDrop);
                    borderColor.targetColor = moveColor;
                    MovePhaseActivatedEvent?.Invoke();
                    break;
                case TurnPhase.Card:
                    EnemyPlanner.PlanAll();
                    MovePhase.targetLocation = new Vector2(100, 0);
                    SlideHand(MovePhaseHandDrop);
                    borderColor.targetColor = defaultColor;
                    CardPhaseActivatedEvent?.Invoke();
                    break;
                case TurnPhase.Enemy:
                    EnemyTurnPhaseActivatedEvent?.Invoke();
                    break;
            }
        }

        private void SlideHand(float offsetY)
        {
            EasePosition handEase = handLocation.GetComponent<EasePosition>();
            handEase.SendToLocation(handEase.targetLocation += new Vector3(0, offsetY, 0));
        }

        private void RefreshPhaseInputState()
        {
            RefreshEndTurnButtonState();

            if (CurrentTurnPhase == TurnPhase.Move)
            {
                Deck.Instance?.SetHandToUnused();
                HexClickPlayerController.instance?.UpdateMovableParticles(this);
            }
            else
            {
                HexClickPlayerController.instance?.ClearMovableParticles();
            }

            Deck.Instance?.MarkPlayabilityDirty();
            Deck.Instance?.UpdatePlayability();
        }

        private void RefreshEndTurnButtonState()
        {
            if (EndTurnButton != null)
                EndTurnButton.interactable = _allowUserInput && !IsMovePhaseActive;
        }

        private void HidePhaseBanners()
        {
            YourTurn.targetLocation = new Vector2(0, 50);
            MovePhase.targetLocation = new Vector2(0, 0);
            CardPhase.targetLocation = new Vector2(0, 0);
            EnemyTurn.targetLocation = new Vector2(0, 50);
        }

        #endregion

        #region Turns

        /// <summary>
        /// The end turn button. In the move phase it moves on to the card phase; in the card phase it ends the
        /// player's turn.
        /// </summary>
        public void PlayerEndTurn()
        {
            if (!Manager.IsCurrent<PlayingState>() ||
                CurrentTurn.entityType != EntityType.Player ||
                !AllowUserInput)
            {
                return;
            }

            if (IsResolvingEvents)
            {
                if (!_endTurnQueued)
                    StartCoroutine(EndTurnAfterEvents());

                return;
            }

            if (IsMovePhaseActive)
            {
                ActivateCardPhase();
                return;
            }

            if (!IsCardPhaseActive)
                return;

            BattleStats.ResetStatsTurn();

            CaptureFinish();
            if (!Manager.IsCurrent<PlayingState>() || _finishCoroutine != null)
                return;

            EntityEndTurn();
            if (!Manager.IsCurrent<PlayingState>() || _finishCoroutine != null)
                return;

            AllowUserInput = false;
        }

        private IEnumerator EndTurnAfterEvents()
        {
            _endTurnQueued = true;
            yield return EventRunner.WaitUntilIdle();
            _endTurnQueued = false;

            if (Manager.IsCurrent<PlayingState>())
                PlayerEndTurn();
        }

        public void EntityEndTurn()
        {
            if (_endingTurn)
                return;

            AbstractEntity entity = CurrentTurn;
            entity.ClearNextTurnActionPreviews();
            entity.EndTurn();

            if (entity.entityType == EntityType.Player)
            {
                TileCountdowns.Tick();
                PlayerRestrictions.EndPlayerTurn();
                TimedSpawns.EndPlayerTurn();
            }

            _endingTurn = true;
            StartCoroutine(StartNextTurnAfterEvents());
        }

        // End-of-turn effects (powers, tiles) land before the next turn starts. With nothing landing, this all
        // happens right away, inside EntityEndTurn.
        private IEnumerator StartNextTurnAfterEvents()
        {
            if (IsResolvingEvents)
                yield return EventRunner.WaitUntilIdle();

            _endingTurn = false;
            if (!Manager.IsCurrent<PlayingState>())
                yield break;

            if (GetFightOutcome() != FightOutcome.Ongoing)
            {
                CaptureFinish();
                yield break;
            }

            HexClickPlayerController.instance.UpdateMovableParticles(this);
            RemoveDeadEntities();
            StartEntityTurn();
        }

        private void StartEntityTurn()
        {
            if (GetFightOutcome() != FightOutcome.Ongoing || !TurnOrder.TryAdvance(out AbstractEntity entity))
                return;

            turnIndicatorManager.SetCurrentTurn(TurnOrder.Indices, entities, TurnOrder.CurrentIndex);

            // Timed spawns arrive before the player's turn starts, so everyone plans around them and the player sees
            // what they'll do. The turn waits while they come in.
            if (entity.entityType == EntityType.Player)
            {
                List<TimedSpawn> due = TimedSpawns.TakeDue();
                if (due.Count > 0)
                {
                    StartCoroutine(BringInTimedSpawnsThenBeginTurn(due, entity));
                    return;
                }
            }

            BeginEntityTurn(entity);
        }

        private void BeginEntityTurn(AbstractEntity entity)
        {
            // The camera follows whoever is taking their turn, and comes back to the player on theirs.
            CombatCamera.Follow(entity);

            if (entity.entityType == EntityType.Player)
            {
                TurnsLeftManager.ShowTurnsUntilNextSpawn(TimedSpawns.TurnsUntilNext);
                ActivateMovePhase();
            }
            else
                SetTurnPhase(TurnPhase.Enemy, force: true);

            entity.StartTurn();

            if (entity.entityType == EntityType.Player)
                EnemyPlanner.PrePlanAll();

            if (entity is NonPlayerEntity nonPlayer)
            {
                // Allies plan again now, against the board as it is: during the player's turn their target may
                // have been pushed, killed, or blocked. Enemies keep the intent they showed the player.
                if (nonPlayer.entityType == EntityType.Friendly)
                    EnemyPlanner.Plan(nonPlayer, showIntent: true, actingNow: true);

                StartCoroutine(TakeNonPlayerTurn(nonPlayer));
            }
        }

        private IEnumerator TakeNonPlayerTurn(NonPlayerEntity entity)
        {
            if (entity.behavior == null)
            {
                EntityEndTurn();
                yield break;
            }

            bool startEffectsLanding = IsResolvingEvents;

            // The pauses are for the camera moving between turns. The turn itself takes as long as its events.
            yield return new WaitForSeconds(TurnPauseSeconds);

            // Its start-of-turn effects (powers, queued actions) land first.
            if (IsResolvingEvents)
                yield return EventRunner.WaitUntilIdle();
            if (!Manager.IsCurrent<PlayingState>())
                yield break;

            // An ally planned against the board as its turn started; those effects may have changed it since.
            if (startEffectsLanding && entity.entityType == EntityType.Friendly && entity.Health > 0)
                EnemyPlanner.Plan(entity, showIntent: true, actingNow: true);

            yield return entity.behavior.MakeTurn();
            if (IsResolvingEvents)
                yield return EventRunner.WaitUntilIdle();

            yield return new WaitForSeconds(TurnPauseSeconds);
            if (!Manager.IsCurrent<PlayingState>())
                yield break;

            EntityEndTurn();
        }

        private static float TurnPauseSeconds => 0.25f / GameSettings.AnimationSpeed;

        private WorldEventRunner CreateEventRunner()
        {
            WorldEventRunner runner = new WorldEventRunner(this);
            runner.Settled += OnEventsSettled;
            return runner;
        }

        // Everything has landed: end the fight if a side won, play the next card the player queued meanwhile, and
        // show the player what they can do now.
        private void OnEventsSettled()
        {
            if (!Manager.IsCurrent<PlayingState>())
                return;

            CaptureFinish();
            if (_finishCoroutine != null || !Manager.IsCurrent<PlayingState>() || !IsPlayerTurnActive())
            {
                CardQueue.Clear();
                return;
            }

            // Its events land like any play's, and when they settle the card after it goes. While allies act on a
            // card (like Volley) input is off, and queued cards wait for them (see TriggerQueuedAllies).
            if (AllowUserInput && CardQueue.TryPlayNext())
                return;

            if (IsMovePhaseActive)
                HexClickPlayerController.instance?.UpdateMovableParticles(this);

            Deck.Instance?.MarkPlayabilityDirty();
            Deck.Instance?.UpdatePlayability();
        }

        /// <summary>The living allies spawned from the named enemies database entry (like "Turret").</summary>
        public List<NonPlayerEntity> LivingAllies(string allyName)
        {
            return TurnOrder.LivingNonPlayers()
                .Where(ally => ally.entityType == EntityType.Friendly && ally.EntryName == allyName)
                .ToList();
        }

        /// <summary>
        /// Every living ally spawned from the named enemies database entry (like "Turret") takes an extra turn
        /// right now, one after another in turn order. It still takes its own turn later. Each plans against the
        /// board as it is, so it does what its intent showed. The player can't act until they're all done.
        /// Allies triggered while others are still going join the end of the line.
        /// </summary>
        public void TriggerAllies(string allyName)
        {
            foreach (NonPlayerEntity ally in TurnOrder.LivingNonPlayers())
            {
                if (ally.entityType == EntityType.Friendly &&
                    ally.behavior != null &&
                    ally.EntryName == allyName)
                {
                    _alliesToTrigger.Enqueue(ally);
                }
            }

            if (_alliesToTrigger.Count > 0 && _triggerAlliesCoroutine == null)
                _triggerAlliesCoroutine = StartCoroutine(TriggerQueuedAllies());
        }

        private IEnumerator TriggerQueuedAllies()
        {
            bool inputWasAllowed = AllowUserInput;
            AllowUserInput = false;
            AbstractEntity cameraFocusBefore = CombatCamera.Focus;

            while (_alliesToTrigger.Count > 0)
            {
                NonPlayerEntity ally = _alliesToTrigger.Dequeue();
                if (ally == null || ally.Health <= 0 || ally.behavior == null || !entities.Contains(ally))
                    continue;

                if (!Manager.IsCurrent<PlayingState>() || _finishCoroutine != null ||
                    GetFightOutcome() != FightOutcome.Ongoing)
                {
                    break;
                }

                // Nothing to do (say, no one in its line): skip it without moving the camera over.
                EnemyPlanner.Plan(ally, showIntent: true, actingNow: true);
                if (ally.plannedAction == null || ally.plannedAction.Count == 0)
                    continue;

                CombatCamera.Follow(ally);

                yield return new WaitForSeconds(TurnPauseSeconds);
                yield return ally.behavior.MakeTurn();
                if (IsResolvingEvents)
                    yield return EventRunner.WaitUntilIdle();
                if (!Manager.IsCurrent<PlayingState>())
                    yield break;

                ally.ClearNextTurnActionPreviews();

                // Plan its real turn again, so its intent shows what it'll do at the end of the player's turn.
                if (ally != null && ally.Health > 0)
                    EnemyPlanner.Plan(ally, showIntent: IsPlayerTurnActive());
            }

            _alliesToTrigger.Clear();
            _triggerAlliesCoroutine = null;

            if (!Manager.IsCurrent<PlayingState>())
                yield break;

            CombatCamera.Follow(cameraFocusBefore != null ? cameraFocusBefore : player);

            // The allies may have killed the last enemy (or something killed the player).
            CaptureFinish();
            if (_finishCoroutine != null || !Manager.IsCurrent<PlayingState>())
                yield break;

            if (inputWasAllowed && IsPlayerTurnActive())
            {
                AllowUserInput = true;

                // Cards the player queued before the allies went play now.
                if (!IsResolvingEvents)
                    CardQueue.TryPlayNext();
            }
        }

        // Dead entities stay on the board until the end of a turn, then leave the fight and shrink away.
        private void RemoveDeadEntities()
        {
            bool removedAny = false;

            for (int i = entities.Count - 1; i >= 0; i--)
            {
                AbstractEntity entity = entities[i];
                if (entity != null && entity.Health > 0)
                    continue;

                removedAny = true;
                if (entity != null)
                {
                    BattleTiles.RemoveForDeadOwner(entity);
                    entity.Die();
                }

                entities.RemoveAt(i);
                if (entity != null)
                    ScaleDownAndDestroy(entity.gameObject);
            }

            if (!removedAny)
                return;

            TurnOrder.Rebuild();
            // The next turn advances from here, so keep the position within [-1, Count - 1].
            TurnOrder.ClampCurrentIndex();
            turnIndicatorManager.Rebuild(entities, TurnOrder.Indices);
            if (TurnOrder.Indices.Count > 0)
                turnIndicatorManager.SetCurrentTurn(TurnOrder.Indices, entities, TurnOrder.CurrentIndex);
        }

        private void ScaleDownAndDestroy(GameObject entityObject)
        {
            if (entityObject == null)
                return;

            LerpPosition lerpPosition = entityObject.GetComponent<LerpPosition>();
            if (lerpPosition != null)
                lerpPosition.targetScale = Vector3.zero;

            EaseScale easeScale = entityObject.GetComponent<EaseScale>();
            if (easeScale == null)
            {
                Destroy(entityObject);
                return;
            }

            easeScale.durationSeconds = Mathf.Max(0.01f, deadEnemyCleanupScaleDuration / GameSettings.AnimationSpeed);
            easeScale.SetScale(Vector3.zero, () =>
            {
                if (entityObject != null)
                    Destroy(entityObject);
            });
        }

        #endregion

        #region Ending the fight

        public FightOutcome GetFightOutcome()
        {
            // Player death always wins ties and must not depend on whether dead entities have already been
            // pruned from the combat entity list.
            if (player == null || player.Health <= 0)
                return FightOutcome.EnemyWon;

            bool anyEnemyAlive = entities.Any(entity =>
                entity != null && entity.entityType == EntityType.Enemy && entity.Health > 0);
            return anyEnemyAlive ? FightOutcome.Ongoing : FightOutcome.PlayerWon;
        }

        /// <summary>Ends the fight if one side has won. A player win waits for death animations first.</summary>
        public void CaptureFinish()
        {
            if (!Manager.IsCurrent<PlayingState>())
                return;

            FightOutcome outcome = GetFightOutcome();
            if (outcome == FightOutcome.EnemyWon)
            {
                if (_finishCoroutine != null)
                {
                    StopCoroutine(_finishCoroutine);
                    _finishCoroutine = null;
                }

                HandleEnemyWin();
                return;
            }

            if (_finishCoroutine == null && outcome == FightOutcome.PlayerWon)
                _finishCoroutine = StartCoroutine(HandlePlayerWinAfterDeaths());
        }

        private IEnumerator HandlePlayerWinAfterDeaths()
        {
            AllowUserInput = false;

            // The rest of what's landing finishes first, like the gold from the card that won.
            if (IsResolvingEvents)
                yield return EventRunner.WaitUntilIdle();

            float waitSeconds = GetLongestPendingDeathAnimation();
            if (waitSeconds > 0f)
                yield return new WaitForSeconds(waitSeconds);

            _finishCoroutine = null;

            FightOutcome outcome = GetFightOutcome();
            if (outcome == FightOutcome.EnemyWon)
                HandleEnemyWin();
            else if (outcome == FightOutcome.PlayerWon)
                HandlePlayerWin();
        }

        private float GetLongestPendingDeathAnimation()
        {
            float longestDuration = 0f;

            foreach (AbstractEntity entity in entities)
            {
                if (entity == null ||
                    entity.entityType != EntityType.Enemy ||
                    entity.Health > 0 ||
                    entity.skeletonAnimation == null)
                {
                    continue;
                }

                Spine.Animation deathAnimation = entity.skeletonAnimation.Skeleton?.Data?.FindAnimation("die");
                if (deathAnimation != null)
                    longestDuration = Mathf.Max(longestDuration, deathAnimation.Duration);
            }

            return longestDuration;
        }

        private void HandlePlayerWin()
        {
            if (!Manager.IsCurrent<PlayingState>())
                return;

            // Winning before the next timed spawn arrives pays a gold for every turn to spare.
            List<EncounterResult> results = new List<EncounterResult>
            {
                new() { type = EncounterResultType.Money, amount = RewardMoney + (TimedSpawns.TurnsUntilNext ?? 0) }
            };
            if (encounterData?.rewards != null)
                results.AddRange(encounterData.rewards);

            ShowEncounterResults(results, false);
        }

        // The enemies only win by killing the player, which ends the run.
        private void HandleEnemyWin()
        {
            if (!Manager.IsCurrent<PlayingState>())
                return;

            if (Manager.GetState<GameOverState>() != null)
                Manager.Change<GameOverState>();
            else
                Debug.LogWarning("GameOverState is not registered on the GameStateManager.");
        }

        private void ShowEncounterResults(List<EncounterResult> results, bool timedOut)
        {
            // Populate before Change: the manager checkpoints the destination before Enter.
            Manager.GetState<EncounterResultState>().SetResults(results, timedOut, IsFinalMapLayer());
            AllowUserInput = false;
            Manager.Change<EncounterResultState>();
        }

        private bool IsFinalMapLayer()
        {
            if (MapState.Instance != null && MapState.Instance.IsCurrentNodeInFinalLayer())
                return true;

            return MapProgressLayerCount > 0 &&
                   MapProgressLayer >= MapProgressLayerCount - 1;
        }

        #endregion

        #region Spawning

        /// <summary>
        /// Places an entity from the enemies database on a tile during a fight, like a turret (an ally) or a
        /// crystal (a neutral). An ally joins the other allies in the turn order, so it acts at the end of the
        /// player's turn; a neutral never takes a turn. Fails when the entry's side in the database isn't the one
        /// asked for, or the tile isn't on the board or already has someone standing on it.
        /// </summary>
        public bool TryPlaceEntity(string entryName, EnemiesData.Side side, Vector2Int position, out AbstractEntity placed)
        {
            placed = null;
            if (!Spawner.TryGetEntry(entryName, side.ToString().ToLowerInvariant(), out EnemiesData.EnemyEntry entry))
                return false;

            if (entry.side != side)
            {
                Debug.LogError($"Cannot place '{entryName}' as {side}: its side in the enemies database is {entry.side}.");
                return false;
            }

            if (!CanSpawnOn(position))
                return false;

            placed = Spawner.Spawn(entry, position, true);
            if (placed == null)
                return false;

            entities.Add(placed);
            RefreshTurnOrderAfterEntitySpawn();
            return true;
        }

        // A board tile (not a wall or a hole) that no living entity stands on.
        public bool CanSpawnOn(Vector2Int position)
        {
            if (!IsBoardHex(position) || _grid.IsWall(position))
                return false;

            return !entities.Any(entity => entity != null && entity.Health > 0 && entity.positionRowCol == position);
        }

        // Brings in the timed spawns whose turn has come, one at a time, then starts the player's turn. They take
        // free tiles in the order starting enemies would: the map's painted enemy spawns, then tiles the map's enemy
        // distance from the player, then the nearest to that distance. A spawn that finds no free tile is skipped
        // until the list comes round again, not retried every turn. Input stays off throughout: the player's turn
        // hasn't started yet.
        private IEnumerator BringInTimedSpawnsThenBeginTurn(List<TimedSpawn> due, AbstractEntity turnEntity)
        {
            List<Vector2Int> boardPositions = SpawnPlacement.OrderedBoardPositions(_grid);
            List<Vector2Int> spots = new SpawnPlacement(_board, _grid, random)
                .ChooseEnemySpawns(boardPositions, player.positionRowCol, boardPositions.Count);
            int nextSpot = 0;

            foreach (TimedSpawn spawn in due)
            {
                // Uses the entry's own side, so a timed spawn can also bring in an ally or a neutral.
                if (!Spawner.TryGetEntry(spawn.enemy, "timed spawn", out EnemiesData.EnemyEntry entry))
                    continue;

                for (int i = 0; i < spawn.Count; i++)
                {
                    while (nextSpot < spots.Count && !CanSpawnOn(spots[nextSpot]))
                        nextSpot++;

                    if (nextSpot >= spots.Count)
                    {
                        Debug.LogWarning($"No free tile for timed spawn '{spawn.enemy}', so it doesn't arrive.");
                        break;
                    }

                    if (!TryPlaceEntity(spawn.enemy, entry.side, spots[nextSpot++], out AbstractEntity placed))
                        continue;

                    EnemyScaling.ApplyHealth(placed);
                    yield return AnimateTimedSpawnArrival(placed);
                    if (!Manager.IsCurrent<PlayingState>())
                        yield break;
                }
            }

            BeginEntityTurn(turnEntity);
        }

        // The camera goes to the new entity's tile while it's still hidden, then it grows in, overshooting a little
        // before it settles, and the camera stays on it a moment.
        private IEnumerator AnimateTimedSpawnArrival(AbstractEntity entity)
        {
            // LerpPosition eases the scale every frame, and on its first frame it takes whatever scale the entity
            // has as its target. Kept off until the entity has grown, it takes the full size instead of the hidden
            // one, and it doesn't fight the grow.
            LerpPosition lerpPosition = entity.GetComponent<LerpPosition>();
            if (lerpPosition != null)
                lerpPosition.enabled = false;

            // Hidden in the same frame it was placed, so it's never drawn at full size first.
            Vector3 restScale = entity.transform.localScale;
            entity.transform.localScale = Vector3.zero;
            CombatCamera.Follow(entity);

            yield return new WaitForSeconds(timedSpawnPanSeconds / GameSettings.AnimationSpeed);

            if (entity != null && !string.IsNullOrWhiteSpace(timedSpawnEffect) && FXManager.Instance != null)
                FXManager.Instance.TryPlay(timedSpawnEffect, entity.transform.position);

            float growSeconds = timedSpawnGrowSeconds / GameSettings.AnimationSpeed;
            for (float elapsed = 0f; entity != null && elapsed < growSeconds; elapsed += Time.deltaTime)
            {
                entity.transform.localScale = restScale * EaseOutBack(elapsed / growSeconds);
                yield return null;
            }

            if (entity == null)
                yield break;

            entity.transform.localScale = restScale;
            if (lerpPosition != null)
                lerpPosition.enabled = true;

            yield return new WaitForSeconds(timedSpawnHoldSeconds / GameSettings.AnimationSpeed);
        }

        // Goes from 0 to 1, rising about 10% past 1 on the way.
        private static float EaseOutBack(float t)
        {
            const float overshoot = 1.70158f;
            float x = Mathf.Clamp01(t) - 1f;
            return 1f + (overshoot + 1f) * x * x * x + overshoot * x * x;
        }

        public void AddEnvironmentPassive(PassiveEntry entry)
        {
            AddEnvironmentPassive(entry, true);
        }

        private void AddEnvironmentPassive(PassiveEntry entry, bool spawnEntities)
        {
            if (entry == null || EnvironmentManager.instance == null)
                return;

            EnvironmentManager.instance.AddPassive(entry);

            if (spawnEntities && SpawnPassiveEntities(entry))
                RefreshTurnOrderAfterEntitySpawn();
        }

        private void SpawnEncounterEnvironmentPassives()
        {
            if (encounterData?.environmentPassives == null || EnvironmentManager.instance == null)
                return;

            foreach (string passiveName in encounterData.environmentPassives)
            {
                if (string.IsNullOrWhiteSpace(passiveName))
                    continue;

                if (!PassiveData.TryGetPassiveEntry(passiveName, out PassiveEntry passiveEntry))
                {
                    Debug.LogError($"Encounter references unknown environment passive: {passiveName}");
                    continue;
                }

                AddEnvironmentPassive(passiveEntry, false);
            }
        }

        private void SpawnActivePassiveEntities()
        {
            if (EnvironmentManager.instance == null)
                return;

            foreach (PassiveEntry entry in EnvironmentManager.instance.GetPassiveEntries())
                SpawnPassiveEntities(entry);
        }

        // Spawns the entities a passive brings with it on random empty tiles.
        private bool SpawnPassiveEntities(PassiveEntry entry)
        {
            if (entry?.EntitySpawns == null || entry.EntitySpawns.Count == 0)
                return false;

            bool spawnedAny = false;
            RandomState spawnRandom = RunInfo.NewRandom($"passive_entity_spawn:{entry.Name}");

            foreach (PassiveEntitySpawn entitySpawn in entry.EntitySpawns)
            {
                if (entitySpawn == null)
                    continue;

                for (int i = 0; i < entitySpawn.Count; i++)
                {
                    if (TrySpawnPassiveEntity(entitySpawn.EntityName, spawnRandom, out AbstractEntity spawned))
                    {
                        EnemyScaling.ApplyHealth(spawned);
                        spawnedAny = true;
                    }
                }
            }

            return spawnedAny;
        }

        private bool TrySpawnPassiveEntity(string entityName, RandomState spawnRandom, out AbstractEntity spawned)
        {
            spawned = null;
            if (string.IsNullOrWhiteSpace(entityName) ||
                !Spawner.TryGetEntry(entityName, "passive entity", out EnemiesData.EnemyEntry entry))
            {
                return false;
            }

            if (!TryGetRandomEmptyHex(spawnRandom, out Vector2Int position))
            {
                Debug.LogWarning($"No empty hex available to spawn passive entity '{entityName}'.");
                return false;
            }

            spawned = Spawner.Spawn(entry, position, true);
            if (spawned != null)
                entities.Add(spawned);

            return spawned != null;
        }

        private bool TryGetRandomEmptyHex(RandomState randomState, out Vector2Int position)
        {
            RandomState positionRandom = randomState ?? random ?? RunInfo.NewRandom("playing");
            List<Vector2Int> empties = SpawnPlacement.OrderedBoardPositions(_grid)
                .Where(p => !entities.Any(e => e.positionRowCol == p))
                .OrderBy(_ => positionRandom.Next())
                .ToList();

            position = empties.FirstOrDefault();
            return empties.Count > 0;
        }

        private void RefreshTurnOrderAfterEntitySpawn()
        {
            TurnOrder.Rebuild();
            TurnOrder.ClampCurrentIndex();
            turnIndicatorManager.Rebuild(entities, TurnOrder.Indices);

            if (TurnOrder.CurrentIndex >= 0)
                turnIndicatorManager.SetCurrentTurn(TurnOrder.Indices, entities, TurnOrder.CurrentIndex);

            EnemyPlanner.ReplanAllAfterSpawn();
        }

        #endregion

        #region Board and entities

        public List<AbstractEntity> GetEntities()
        {
            return entities;
        }

        public bool EntitiesOnHex(Vector2Int coords, out List<AbstractEntity> list)
        {
            list = entities.FindAll(e => e.positionRowCol == coords);
            return list.Count > 0;
        }

        public List<AbstractEntity> GetAdjacentEntities(Vector2Int center)
        {
            List<AbstractEntity> adjacentEntities = new List<AbstractEntity>();

            foreach (Vector2Int adjacentPosition in HexGridManager.AdjacentHexes(center))
            {
                if (EntitiesOnHex(adjacentPosition, out List<AbstractEntity> entitiesOnHex))
                    adjacentEntities.AddRange(entitiesOnHex);
            }

            return adjacentEntities;
        }

        public List<AbstractEntity> GetAdjacentEnemies(Vector2Int center)
        {
            return GetAdjacentEntities(center)
                .Where(entity => entity != null && entity.entityType == EntityType.Enemy)
                .ToList();
        }

        public bool IsPlayerAttackTarget(AbstractEntity entity)
        {
            return entity != null &&
                   entity.Health > 0 &&
                   (entity.entityType == EntityType.Enemy || entity.entityType == EntityType.Neutral);
        }

        // A board tile with no one on it.
        public bool IsValidHex(Vector2Int coords)
        {
            return IsBoardHex(coords) && !EntitiesOnHex(coords, out _);
        }

        internal bool IsBoardHex(Vector2Int coords)
        {
            return _grid != null && _grid.HexType(coords) != "none";
        }

        /// <summary>
        /// Steps from a tile to every tile the player could walk to from there, going around every other entity
        /// and paying for climbs.
        /// </summary>
        public Dictionary<Vector2Int, int> PlayerWalkDistances(Vector2Int from)
        {
            List<Vector2Int> blockers = entities
                .Where(entity => entity != null && entity.entityType != EntityType.Player)
                .Select(entity => entity.positionRowCol)
                .ToList();

            return HexGridManager.Instance.CalculateDistanceMap(from, blockers, includeElevationCosts: true);
        }

        public bool MoveEntity(AbstractEntity entity, string direction, int distance)
        {
            if (entity == null || entity.Health <= 0)
                return false;

            return TryMoveEntity(entity, HexGridManager.MoveHex(entity.positionRowCol, direction, distance), distance);
        }

        public bool MoveEntity(AbstractEntity entity, Vector2Int target)
        {
            if (entity == null || entity.Health <= 0)
                return false;

            return TryMoveEntity(entity, target, 1);
        }

        private bool TryMoveEntity(AbstractEntity entity, Vector2Int target, int distance)
        {
            if (!IsValidHex(target) || IsMovementBlocked(entity, distance))
                return false;

            entity.MoveEntity(target);
            EnemyPlanner.QueueIntentRefresh(entity);

            if (entity.entityType == EntityType.Player)
            {
                RecordPlayerMove(entity, target, distance);
                Deck.Instance?.MarkPlayabilityDirty();
            }

            return true;
        }

        public bool SwapEntities(AbstractEntity first, AbstractEntity second)
        {
            if (first == null ||
                second == null ||
                first == second ||
                first.Health <= 0 ||
                second.Health <= 0)
            {
                return false;
            }

            Vector2Int firstPosition = first.positionRowCol;
            Vector2Int secondPosition = second.positionRowCol;
            if (firstPosition == secondPosition ||
                !IsBoardHex(firstPosition) ||
                !IsBoardHex(secondPosition) ||
                HasOtherLiveEntityOnHex(firstPosition, first, second) ||
                HasOtherLiveEntityOnHex(secondPosition, first, second) ||
                IsMovementBlocked(first, 1) ||
                IsMovementBlocked(second, 1))
            {
                return false;
            }

            first.MoveEntity(secondPosition);
            second.MoveEntity(firstPosition);

            EnemyPlanner.QueueIntentRefresh(first);
            EnemyPlanner.QueueIntentRefresh(second);

            if (first.entityType == EntityType.Player)
                RecordPlayerMove(first, secondPosition, 1);
            if (second.entityType == EntityType.Player)
                RecordPlayerMove(second, firstPosition, 1);

            Deck.Instance?.MarkPlayabilityDirty();
            return true;
        }

        private bool IsMovementBlocked(AbstractEntity entity, int distance)
        {
            if (entity == null)
                return true;

            if (entity.entityType == EntityType.Player && PlayerRestrictions.MovementBlocked)
                return true;

            return entity.StatusesBlockMovement(Mathf.Max(1, distance));
        }

        private bool HasOtherLiveEntityOnHex(Vector2Int coords, AbstractEntity first, AbstractEntity second)
        {
            return EntitiesOnHex(coords, out List<AbstractEntity> entitiesOnHex) &&
                   entitiesOnHex.Any(entity =>
                       entity != null && entity.Health > 0 && entity != first && entity != second);
        }

        // Counts the move and fires the landing: battle tiles there first, then the tile's own events.
        private void RecordPlayerMove(AbstractEntity playerEntity, Vector2Int target, int distance)
        {
            PlayerRestrictions.RecordPlayerMoves(Mathf.Max(1, distance));

            BattleTiles.TriggerLand(target, playerEntity);
            if (playerEntity != null && playerEntity.Health > 0)
                TileTriggers.TriggerPlayerTile(target, playerEntity, TriggerEventTime.Land);

            BattleStats.TilesMovedThisBattle += distance;
            BattleStats.TilesMovedThisTurn += distance;
        }

        /// <summary>
        /// Damages everyone on a tile and applies the status. The attacker is whoever made the attack, when it's
        /// known: an attack passes over anyone <see cref="EntitySides.IsSpared"/> from it, like the player's area
        /// attack over allies, or an enemy's attack over a crystal.
        /// </summary>
        public WorldEventResult DamageEntities(
            Vector2Int coords,
            int dmg,
            AbstractStatus status,
            AbstractWorldEvent sourceEvent = null,
            AbstractEntity attacker = null)
        {
            WorldEventResult result = new WorldEventResult(sourceEvent);

            foreach (AbstractEntity entity in entities)
            {
                if (entity.positionRowCol != coords || EntitySides.IsSpared(attacker, entity))
                    continue;

                float healthBeforeDamage = entity.Health;
                entity.Damage(dmg);

                if (healthBeforeDamage > 0)
                {
                    result.DamagedEntities.Add(entity);
                    if (entity.Health <= 0)
                        result.DefeatedEntities.Add(entity);
                }

                entity.ApplyStatus(status);
                StatusApplicationFx.TryPlay(status, entity);
            }

            foreach (AbstractEntity defeatedEntity in result.DefeatedEntities)
                BattleTiles.RemoveForDeadOwner(defeatedEntity);

            return result;
        }

        /// <summary>
        /// Re-plans an entity's intent (once the move phase is over) after something changed what its plan would
        /// do, so its preview stays true.
        /// </summary>
        public void RefreshIntent(AbstractEntity entity)
        {
            EnemyPlanner.QueueIntentRefresh(entity);
        }

        /// <summary>
        /// Shows an entity's planned intent again with fresh numbers, without re-planning it, after something changed
        /// how hard its plan hits but not what it does (see EnemyPlanner.QueueIntentReshow).
        /// </summary>
        public void ReshowIntent(AbstractEntity entity)
        {
            EnemyPlanner.QueueIntentReshow(entity);
        }

        /// <summary>Shows a tile's icon: a battle tile's, else a countdown's, else the tile type's own.</summary>
        internal void RefreshTileIcon(Vector2Int position)
        {
            if (HexGridManager.Instance == null)
                return;

            if (!BattleTiles.TryGetIcon(position, out string icon) && !TileCountdowns.TryGetIcon(position, out icon))
            {
                icon = HexGridManager.Instance.BoardDictionary.TryGetValue(position, out string tileId) &&
                       TileData.tiles.TryGetValue(tileId, out TileEntry tile)
                    ? tile.icon
                    : "none";
            }

            HexGridManager.Instance.SetHexIcon(position, icon);
        }

        #endregion
    }
}
