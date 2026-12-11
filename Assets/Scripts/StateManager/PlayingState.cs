using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cards.Actions;
using Cards.CardEvents;
using Entities;
using Entities.Enemies;
using Grid;
using Passives;
using ScriptableObjects;
using Serializer;
using Types.CardRestrictions;
using Types.Passives;
using Types.Statuses;
using Types.Tiles;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Util;

namespace StateManager
{
    public class PlayingState : GameState
    {
        public enum TurnPhase
        {
            None,
            Move,
            Card,
            Enemy
        }

        private bool _allowUserInput = true;
        

        public bool AllowUserInput
        {
            get => _allowUserInput;
            set
            {
                bool changed = _allowUserInput != value;
                _allowUserInput = value;
                Deck.Instance.SetInactive(!value, false);
                RefreshEndTurnButtonState();
                RedrawButton.interactable = value;

                Deck.Instance.UpdatePlayability();

                foreach (Vector2Int hex in HexGridManager.Instance.BoardDictionary.Keys)
                {
                    HexGridManager.Instance.GetWorldHexObject(hex).GetComponent<HexPreviewHandler>().DisablePreview =
                        !value;
                }   
            }
        }

        public readonly List<AbstractEntity> entities = new();
        private HexGridManager _grid = null!;
        public Player player;
        public GameObject gameUI;
        public EnemiesData enemiesData;
        protected RandomState random;
        
        public void Start()
        {
            random = RunInfo.NewRandom("playing");
        }
        
        public Button EndTurnButton;
        public Button RedrawButton;
        public GameObject handLocation;

        public TurnsLeftManager TurnsLeftManager;
        private int turnsLeft = -1;

        public EaseColor borderColor;
        public Color defaultColor;
        public Color moveColor;
        
        public static int RewardMoney;
        public static EncounterData encounterData;
        [Header("Encounter Results")]
        [SerializeField, Min(0)] private int timeoutGoldPenalty = 5;
        [SerializeField, Min(0f)] private float timeoutHealthPenalty = 10f;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ResetStaticsOnLoad()
        {
            ResetStatics();
        }

        public static void ResetStatics()
        {
            RewardMoney = 0;
            encounterData = null;
            MapProgressLayer = 0;
            MapProgressLayerCount = 1;
        }

        public static int MapProgressLayer;
        public static int MapProgressLayerCount = 1;
        
        public EasePosition TurnIndicator;

        public GOList GoList;

        
        public TurnIndicatorManager turnIndicatorManager;

        [Header("Turn Phase Events")]
        public UnityEvent MovePhaseActivatedEvent;
        public UnityEvent CardPhaseActivatedEvent;
        public UnityEvent EnemyTurnPhaseActivatedEvent;
        
        private readonly List<int> _turnOrder = new();
        private int _currentTurnIndex;
        // Whose turn it is, kept so rebuilding the turn order (after a death or spawn) stays on them.
        private AbstractEntity _currentTurnEntity;
        public AbstractEntity CurrentTurn => entities[_turnOrder[_currentTurnIndex]];
        public TurnPhase CurrentTurnPhase { get; private set; } = TurnPhase.None;
        public bool IsMovePhaseActive => CurrentTurnPhase == TurnPhase.Move;
        public bool IsCardPhaseActive => CurrentTurnPhase == TurnPhase.Card;
        public bool IsEnemyTurnPhaseActive => CurrentTurnPhase == TurnPhase.Enemy;
        public bool CanPlayerMove => IsMovePhaseActive && AllowUserInput && IsPlayerTurnActive();
        public bool CanPlayerPlayCards => IsCardPhaseActive && AllowUserInput && IsPlayerTurnActive();
        private float _autoEndReadyTime = -1f;
        private const float AutoEndDelaySeconds = 0.5f;
        private Coroutine _finishCoroutine;
        public GameObject StepsLeftObject;
        
        [SerializeField] private float deadEnemyCleanupScaleDuration = 0.2f;
        [SerializeField] private float disabledTileOpacity = 0.6f;
        [Header("Camera Follow")]
        [SerializeField] private Transform cameraFollowRig;
        [SerializeField, Min(0f)] private float cameraFollowSpeed = 5f;
        [SerializeField, Min(0f)] private float cameraResetDuration = 0.5f;
        [Tooltip("Zooming out on this camera blends the focus from the followed entity to hex (0, 0). Found automatically if empty.")]
        [SerializeField] private ZoomCamera zoomCamera;
        private readonly HashSet<Vector2Int> _tilesUsedThisTurn = new();
        private readonly HashSet<Vector2Int> _tilesUsedThisCombat = new();
        private readonly HashSet<NonPlayerEntity> _enemiesNeedingIntentRefresh = new();
        // Allies a card told to take an extra turn now (see TriggerAllies), and the routine running them.
        private readonly Queue<NonPlayerEntity> _alliesToTrigger = new();
        private Coroutine _triggerAlliesCoroutine;
        private readonly Dictionary<AbstractEntity, Vector2Int> _enemyPlanningPositions = new();
        private readonly List<ICardPlayRestriction> _temporaryCardPlayRestrictions = new();
        private readonly List<ICardPlayRestriction> _combatCardPlayRestrictions = new();
        private int _cardRestrictionVersion;
        private bool _playerMovementBlockedThisTurn;
        private bool _playerMovementBlockedThisCombat;
        private RunInfo _subscribedRunInfo;
        private readonly Dictionary<Vector2Int, TileCountdownRuntimeState> _tileCountdownStates = new();
        private List<TileCountdownSaveData> _loadedTileCountdownStates;
        private readonly Dictionary<Vector2Int, BattleTileInstance> _battleTiles = new();
        private List<BattleTileSaveData> _loadedBattleTileStates;
        private Vector3 _cameraResetPosition;
        private Vector3 _cameraWorldOrigin;
        // The world distance between neighboring hexes, and how many hexes away from its tile a sprite can be
        // and still have the camera follow it there.
        private float _hexWorldSpacing;
        private const float MaxFollowedSlideHexes = 6f;
        private bool _hasCameraResetPosition;
        private bool _cameraFollowActive;
        private AbstractEntity cameraFollowEntity;
        private GameObject _selectedHexCircle;
        public int PlayerMovesThisTurn { get; private set; }
        
        

        private class TileCountdownRuntimeState
        {
            public int turnsRemaining;
            public bool exploded;
            public bool iconCleared;
        }

        [Header("Phases")] 
        [SerializeField] private EasePosition YourTurn;
        [SerializeField] private EasePosition EnemyTurn;
        [SerializeField] private EasePosition MovePhase;
        [SerializeField] private EasePosition CardPhase;

        // How far the hand slides down while the move phase is active.
        public const float MovePhaseHandDrop = 100f;

        [Header("Enemy Scaling")]
        [Min(0)]
        [SerializeField] private int enemyScalingStartLayer = 1;
        [Min(0f)]
        [SerializeField] private float enemyHealthScalePerMapLayer = 0.15f;
        [Min(0f)]
        [SerializeField] private float enemyDamageScalePerMapLayer = 0.1f;

        public EaseScale playingUI;
        public EasePosition playingHealth;
        public IReadOnlyDictionary<Vector2Int, BattleTileInstance> BattleTiles => _battleTiles;
        
        public override void Enter()
        {
            _finishCoroutine = null;
            PlayWindowInSound();
            playingHealth.targetLocation = new Vector3(0, 0, 0);
            _battleTiles.Clear();
            _loadedBattleTileStates = null;
            Debug.Log("Save is  " + SaveData);
            if (SaveData != null)
            {
                PlayingStateSaveData saveData = (PlayingStateSaveData) SaveData;
                encounterData = saveData.encounterData;
                RewardMoney = saveData.rewardMoney;
                MapProgressLayer = saveData.mapProgressLayer;
                MapProgressLayerCount = Mathf.Max(1, saveData.mapProgressLayerCount);
                _loadedTileCountdownStates = saveData.tileCountdownStates;
                _loadedBattleTileStates = saveData.battleTiles;
                SaveData = null;
            }
            
            if (random == null)
            {
                random = RunInfo.NewRandom("playing");
            }
            
            MoveEntitiesIn();
            InitializeDeckAndGrid();
            SetupInitialTiles();
            RestoreOrInitializeTileCountdownStates();
            ResetCombatTileTriggers();
            SpawnEncounterEnvironmentPassives();
            ApplyBoardBackground();
            RunInfo.Instance.CurrentSteps = 0;
            SubscribeToRunInfoEvents();
            _enemyPlanningPositions.Clear();
            _currentTurnEntity = null;
            _alliesToTrigger.Clear();
            _triggerAlliesCoroutine = null;
            SetupEntities();
            RestoreBattleTiles();
            RebuildTurnOrder();
            SetupUI();
            _currentTurnIndex = -1;
            EnableTileHovers();
            UpdateNextTurnAttacks();
            SetupPlayerHand();
            SetupTurnsLeft(encounterData);

            playingUI.SetScale(Vector3.one);
            
            
            turnIndicatorManager.Rebuild(entities, _turnOrder);
            StartCoroutine(WaitFrame());
            StartEntityTurn();
            // TurnIndicator.SendToLocation(new Vector3(0, 0, 0));
            BattleStats.ResetStatsBattle();
            
            HexGridManager.Instance.RegisterHexClickCallback(HexClickPlayerController.StaticHexClickCallback);
            HexGridManager.Instance.RegisterHexHoverEnterCallback(HexClickPlayerController.StaticHexHoverOnCallback);
            HexGridManager.Instance.RegisterHexHoverExitCallback(HexClickPlayerController.StaticHexHoverOffCallback);

            // Right click entity event
            HexGridManager.Instance.RegisterHexClickCallback(HexClicked);
            ClearCircleThing();
            cameraFollowEntity = player;
            RefreshSelectedEntityCircle();
            
            foreach (var e in entities)
            {
                StartCoroutine(WaitFrameMove(e));
                

                if (e.entityType != EntityType.Player)
                    e.Health = e.initialHealth;
            }

            BeginCameraFollow();

        }

        private void ClearCircleThing()
        {
            _selectedHexCircle = null;
            foreach (GameObject hexGO in HexGridManager.Instance._hexObjects.Values)
            {
                GOList list = hexGO != null ? hexGO.GetComponent<GOList>() : null;
                if (list != null && list.TryGetValue("CircleThing", out GameObject circle) && circle != null)
                    circle.SetActive(false);
            }
        }

        private void RefreshSelectedEntityCircle()
        {
            GameObject nextCircle = null;
            if (cameraFollowEntity != null && cameraFollowEntity.Health > 0 &&
                HexGridManager.Instance != null &&
                HexGridManager.Instance._hexObjects.TryGetValue(cameraFollowEntity.positionRowCol, out GameObject hex) &&
                hex != null)
            {
                GOList list = hex.GetComponent<GOList>();
                if (list != null)
                    list.TryGetValue("CircleThing", out nextCircle);
            }

            if (_selectedHexCircle == nextCircle)
                return;

            if (_selectedHexCircle != null)
                _selectedHexCircle.SetActive(false);

            _selectedHexCircle = nextCircle;
            if (_selectedHexCircle != null)
                _selectedHexCircle.SetActive(true);
        }

        public void HexClicked(Vector2Int vector2, GameObject go, PointerEventData.InputButton inputButton)
        {
            if (inputButton == PointerEventData.InputButton.Right)
            {
                if (EntitiesOnHex(vector2, out var abstractEntities))
                {
                    cameraFollowEntity = abstractEntities[0];
                    RefreshSelectedEntityCircle();
                }
            }
        }

        IEnumerator WaitFrameMove(AbstractEntity e)
        {
            yield return new WaitForEndOfFrame();
            e.MoveEntity(e.positionRowCol);
        }

        IEnumerator WaitFrame()
        {
            yield return new WaitForFixedUpdate();
            turnIndicatorManager.SetCurrentTurn(_turnOrder, entities, 0);
        }
        
        // TODO: Add speed stuff so you can have more turns more often
        // The player goes first, then allies, so they act at the end of the player's turn, then everyone
        // else. Each group keeps the order it spawned in. If it's someone's turn, it stays theirs.
        private void RebuildTurnOrder()
        {
            _turnOrder.Clear();

            for (int group = 0; group < 3; group++)
            {
                for (int i = 0; i < entities.Count; i++)
                {
                    if (TurnGroup(entities[i]) == group)
                        _turnOrder.Add(i);
                }
            }

            if (_currentTurnEntity == null)
                return;

            int position = _turnOrder.FindIndex(index => entities[index] == _currentTurnEntity);
            if (position >= 0)
                _currentTurnIndex = position;
        }

        private static int TurnGroup(AbstractEntity entity)
        {
            if (entity == null)
                return 2;

            if (entity.entityType == EntityType.Player)
                return 0;

            return entity.entityType == EntityType.Friendly ? 1 : 2;
        }

        // Whether first takes its turn before second in a round.
        private bool ActsBefore(AbstractEntity first, AbstractEntity second)
        {
            int firstGroup = TurnGroup(first);
            int secondGroup = TurnGroup(second);
            if (firstGroup != secondGroup)
                return firstGroup < secondGroup;

            return entities.IndexOf(first) < entities.IndexOf(second);
        }

        // The living non-player entities in the order they act: allies, then enemies.
        private List<NonPlayerEntity> LivingNonPlayersInTurnOrder()
        {
            return entities
                .OfType<NonPlayerEntity>()
                .Where(entity => entity != null && entity.Health > 0)
                .OrderBy(TurnGroup)
                .ToList();
        }

        public void Update()
        {
            if (!GameStateManager.Instance.IsCurrent<PlayingState>())
                return;

            RefreshMovedEnemyIntents();

            if (CheckForFinish() != "none")
            {
                CaptureFinish();
                return;
            }

            TryAutoEndPlayerTurn();
        }

        private void LateUpdate()
        {
            // Read the final position after movement, pushes, and swaps this frame.
            if (GameStateManager.Instance != null && GameStateManager.Instance.IsCurrent<PlayingState>())
                RefreshSelectedEntityCircle();

            if (cameraFollowRig == null)
                return;

            if (_cameraFollowActive)
            {
                // Keeps pace with the turns, which also speed up with the animation speed setting.
                Vector3 targetPosition = GetCameraFollowTarget();
                cameraFollowRig.position = Vector3.Lerp(
                    cameraFollowRig.position,
                    targetPosition,
                    GetCameraEaseT(cameraFollowSpeed * GameSettings.AnimationSpeed));
            }
        }

        private void BeginCameraFollow()
        {
            ResolveCameraFollowRig();
            if (cameraFollowRig == null || player == null || HexGridManager.Instance == null)
                return;

            if (!_hasCameraResetPosition)
            {
                _cameraResetPosition = cameraFollowRig.position;
                _hasCameraResetPosition = true;
            }

            // The scene camera is framed on hex (0, 0). Keep that fixed baseline so
            // the camera shifts with the player wherever they spawn. Work it out from
            // the grid rather than the tile there: a map can have a wall or hole at
            // (0, 0), and falling back to the player's tile pinned the camera.
            _cameraWorldOrigin = HexGridManager.Instance.GetHexWorldPosition(Vector2Int.zero);
            _hexWorldSpacing = Vector3.Distance(
                _cameraWorldOrigin,
                HexGridManager.Instance.GetHexWorldPosition(
                    HexGridManager.MoveHex(Vector2Int.zero, HexGridManager.HexDirections[0], 1)));
            _cameraFollowActive = true;

            EasePosition resetEase = cameraFollowRig.GetComponent<EasePosition>();
            if (resetEase != null)
            {
                resetEase.isLocal = false;
                resetEase.InstantSend(cameraFollowRig.position);
            }
        }

        private void EndCameraFollow()
        {
            _cameraFollowActive = false;
            if (!_hasCameraResetPosition || cameraFollowRig == null)
                return;

            EasePosition resetEase = cameraFollowRig.GetComponent<EasePosition>();
            if (resetEase == null)
                resetEase = cameraFollowRig.gameObject.AddComponent<EasePosition>();

            resetEase.isLocal = false;
            resetEase.durationSeconds = cameraResetDuration;
            resetEase.targetLocation = _cameraResetPosition;
        }

        private void ResolveCameraFollowRig()
        {
            if (cameraFollowRig != null)
                return;

            Camera mainCamera = Camera.main;
            if (mainCamera == null)
                return;

            Transform cameraTransform = mainCamera.transform;
            cameraFollowRig = cameraTransform.parent != null && cameraTransform.parent.parent != null
                ? cameraTransform.parent.parent
                : cameraTransform.parent != null
                    ? cameraTransform.parent
                    : cameraTransform;
        }

        private Vector3 GetCameraFollowTarget()
        {
            Vector3 focusPosition = GetCameraFocusWorldPosition();
            Vector3 focusOffset = focusPosition - _cameraWorldOrigin;
            return new Vector3(
                _cameraResetPosition.x + focusOffset.x,
                _cameraResetPosition.y + focusOffset.y,
                _cameraResetPosition.z);
        }

        // What the camera centers on (and zooms toward). At the default zoom it's the followed
        // entity; zooming out slides it toward hex (0, 0), reaching it at full zoom out.
        public Vector3 GetCameraFocusWorldPosition()
        {
            // A followed entity that died and was destroyed mid-turn hands the camera back to the player.
            AbstractEntity focusEntity = cameraFollowEntity != null ? cameraFollowEntity : player;
            Vector3 entityPosition = GetEntityFocusWorldPosition(focusEntity);
            return Vector3.Lerp(entityPosition, _cameraWorldOrigin, GetZoomOutFocusBlend());
        }

        // The world point where the camera follow places its focus once it catches up: hex (0, 0)'s
        // spot in the reset framing, carried along with the rig. It sits still relative to the
        // camera rig, so zooming toward it moves along a fixed line instead of chasing the focus
        // while the rig is still moving.
        public bool TryGetCameraAnchorWorldPosition(out Vector3 anchor)
        {
            anchor = default;
            if (!_cameraFollowActive || cameraFollowRig == null)
                return false;

            anchor = cameraFollowRig.position + (_cameraWorldOrigin - _cameraResetPosition);
            return true;
        }

        private float GetZoomOutFocusBlend()
        {
            // The (0, 0) origin is only known once the camera starts following this fight.
            if (!_cameraFollowActive)
                return 0f;

            ResolveZoomCamera();
            return zoomCamera != null ? Mathf.SmoothStep(0f, 1f, zoomCamera.ZoomOutAmount) : 0f;
        }

        private void ResolveZoomCamera()
        {
            if (zoomCamera != null)
                return;

            if (cameraFollowRig != null)
                zoomCamera = cameraFollowRig.GetComponentInChildren<ZoomCamera>(true);

            if (zoomCamera == null)
                zoomCamera = FindFirstObjectByType<ZoomCamera>();
        }

        // Where the camera looks for an entity: its tile, shifted by however far its sprite still has to slide
        // to get there. A move changes the tile at once while the sprite eases over, so following the tile
        // alone made the camera lurch ahead at every step. A sprite far from its tile (like one sliding onto
        // the board as a fight starts) isn't followed.
        private Vector3 GetEntityFocusWorldPosition(AbstractEntity entity)
        {
            Vector3 tilePosition = GetEntityHexWorldPosition(entity);
            if (entity == null || !entity.TryGetComponent(out LerpPosition lerpPosition))
                return tilePosition;

            Transform entityTransform = entity.transform;
            Vector3 restPosition = lerpPosition.isLocal && entityTransform.parent != null
                ? entityTransform.parent.TransformPoint(lerpPosition.targetLocation)
                : lerpPosition.targetLocation;
            Vector3 slideLeft = entityTransform.position - restPosition;

            return slideLeft.magnitude <= MaxFollowedSlideHexes * _hexWorldSpacing
                ? tilePosition + slideLeft
                : tilePosition;
        }

        private Vector3 GetEntityHexWorldPosition(AbstractEntity entity)
        {
            if (entity != null &&
                HexGridManager.Instance != null &&
                HexGridManager.Instance._hexObjects.TryGetValue(entity.positionRowCol, out GameObject tile) &&
                tile != null)
            {
                return tile.transform.position;
            }

            return entity != null ? entity.transform.position : Vector3.zero;
        }

        private float GetCameraEaseT(float speed)
        {
            return speed <= 0f ? 1f : 1f - Mathf.Exp(-speed * Time.deltaTime);
        }

        private void TryAutoEndPlayerTurn()
        {
            if (!GameSettings.AutoEndTurn)
            {
                ResetAutoEndTimer();
                return;
            }

            if (!AllowUserInput)
            {
                ResetAutoEndTimer();
                return;
            }

            if (!IsPlayerTurnActive())
            {
                ResetAutoEndTimer();
                return;
            }

            if (Deck.Instance == null || HexClickPlayerController.instance == null)
            {
                ResetAutoEndTimer();
                return;
            }

            if (IsMovePhaseActive)
            {
                if (HasReachableMove())
                {
                    ResetAutoEndTimer();
                    return;
                }

                ResetAutoEndTimer();
                ActivateCardPhase();
                return;
            }

            if (!IsCardPhaseActive)
            {
                ResetAutoEndTimer();
                return;
            }

            if (HasResolvingCard() || HasPlayableCard() || HasPendingPlayerAttack())
            {
                ResetAutoEndTimer();
                return;
            }

            if (!TryWaitForAutoEndDelay())
                return;

            PlayerEndTurn();
        }

        private bool TryWaitForAutoEndDelay()
        {
            if (_autoEndReadyTime < 0f)
            {
                _autoEndReadyTime = Time.time + AutoEndDelaySeconds;
                return false;
            }

            if (Time.time < _autoEndReadyTime)
                return false;

            if (IsBackgroundAnimationRunning())
                return false;

            ResetAutoEndTimer();
            return true;
        }

        private void ResetAutoEndTimer()
        {
            _autoEndReadyTime = -1f;
        }

        private bool IsBackgroundAnimationRunning()
        {
            return SpawnBG.instance != null && SpawnBG.instance.IsColorAnimationRunning;
        }

        public bool IsPlayerTurnActive()
        {
            if (_turnOrder.Count == 0 || _currentTurnIndex < 0 || _currentTurnIndex >= _turnOrder.Count)
                return false;

            int entityIndex = _turnOrder[_currentTurnIndex];
            return entityIndex >= 0 &&
                   entityIndex < entities.Count &&
                   entities[entityIndex].entityType == EntityType.Player;
        }

        public int GetTurnPhaseSignature()
        {
            return (int)CurrentTurnPhase;
        }

        public void ActivateMovePhase()
        {
            if (!IsPlayerTurnActive())
                return;

            SetTurnPhase(TurnPhase.Move);
        }

        public void ActivateCardPhase()
        {
            if (!IsPlayerTurnActive())
                return;

            SetTurnPhase(TurnPhase.Card);
        }

        private void ActivateEnemyTurnPhase()
        {
            SetTurnPhase(TurnPhase.Enemy, force: true);
        }

        private void SetTurnPhase(TurnPhase turnPhase, bool force = false)
        {
            if (!force && CurrentTurnPhase == turnPhase)
                return;

            CurrentTurnPhase = turnPhase;
            ResetAutoEndTimer();
            RefreshPhaseInputState();

            switch (turnPhase)
            {
                case TurnPhase.Move:
                    OnMovePhaseActivated();
                    MovePhaseActivatedEvent?.Invoke();
                    break;
                case TurnPhase.Card:
                    PlanAllEnemiesAfterPlayerMove();
                    OnCardPhaseActivated();
                    CardPhaseActivatedEvent?.Invoke();
                    break;
                case TurnPhase.Enemy:
                    OnEnemyTurnPhaseActivated();
                    EnemyTurnPhaseActivatedEvent?.Invoke();
                    break;
            }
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

        public void OnAllPhasesEnd()
        {
            YourTurn.targetLocation = new Vector2(0, 50);
            MovePhase.targetLocation = new Vector2(0, 0);
            CardPhase.targetLocation = new Vector2(0, 0);
            EnemyTurn.targetLocation = new Vector2(0, 50);
        }
        
        public virtual void OnMovePhaseActivated()
        {
            // YourTurn.targetLocation = new Vector2(0, 0);
            MovePhase.targetLocation = new Vector2(0, 0);
            handLocation.GetComponent<EasePosition>().SendToLocation(handLocation.GetComponent<EasePosition>().targetLocation += new Vector3(0, -MovePhaseHandDrop, 0));
            borderColor.targetColor = moveColor;
            // CardPhase.targetLocation = new Vector2(0, 0);
            // EnemyTurn.targetLocation = new Vector2(0, 0);

            // StepsLeftObject.GetComponent<EaseScale>().SetScale(Vector3.one);
        }

        public virtual void OnCardPhaseActivated()
        {
            // YourTurn.targetLocation = new Vector2(0, 0);
            MovePhase.targetLocation = new Vector2(100, 0);
            handLocation.GetComponent<EasePosition>().SendToLocation(handLocation.GetComponent<EasePosition>().targetLocation += new Vector3(0, MovePhaseHandDrop, 0));
            borderColor.targetColor = defaultColor;
            // CardPhase.targetLocation = new Vector2(0, -14);
            // EnemyTurn.targetLocation = new Vector2(0, 50);
            // StepsLeftObject.GetComponent<EaseScale>().SetScale(Vector3.zero);
        }

        public virtual void OnEnemyTurnPhaseActivated()
        {
            // YourTurn.targetLocation = new Vector2(0, 50);
            // MovePhase.targetLocation = new Vector2(0, 0);
            // CardPhase.targetLocation = new Vector2(0, 0);
            // EnemyTurn.targetLocation = new Vector2(0, 0);
        }

        private void QueueEnemyIntentRefreshAfterMove(AbstractEntity movedEntity)
        {
            if (movedEntity is not NonPlayerEntity enemy)
                return;

            enemy.ClearIntentVisuals();

            if (enemy.Health > 0 && IsPlayerTurnActive())
            {
                _enemiesNeedingIntentRefresh.Add(enemy);
            }
        }

        private void RefreshMovedEnemyIntents()
        {
            if (_enemiesNeedingIntentRefresh.Count == 0)
                return;

            if (IsMovePhaseActive)
                return;

            if (!IsPlayerTurnActive())
            {
                _enemiesNeedingIntentRefresh.Clear();
                return;
            }

            foreach (NonPlayerEntity enemy in _enemiesNeedingIntentRefresh)
            {
                if (enemy != null && enemy.Health > 0 && entities.Contains(enemy))
                {
                    PlanEnemyNextTurn(enemy, true);
                }
            }

            _enemiesNeedingIntentRefresh.Clear();
        }

        private void PlanAllEnemiesAfterPlayerMove()
        {
            _enemiesNeedingIntentRefresh.Clear();
            _enemyPlanningPositions.Clear();

            // In turn order, so each one plans around where the ones acting before it will have moved.
            foreach (NonPlayerEntity enemy in LivingNonPlayersInTurnOrder())
                PlanEnemyNextTurn(enemy, true);
        }

        private void PrePlanAllEnemiesBeforePlayerMove()
        {
            _enemiesNeedingIntentRefresh.Clear();
            _enemyPlanningPositions.Clear();

            foreach (NonPlayerEntity enemy in LivingNonPlayersInTurnOrder())
                PrePlanEnemyNextTurn(enemy, true);
        }

        private bool HasResolvingCard()
        {
            return Deck.Instance.Hand.Any(card => card != null && card.played);
        }

        private bool HasPlayableCard()
        {
            if (!CanPlayerPlayCards)
                return false;

            foreach (CardMonobehaviour card in Deck.Instance.Hand)
            {
                if (card == null || card.played || card.onlyDisplay)
                    continue;

                int cost = (int)(card.CostOverride > -1 ? card.CostOverride : card.Card.Cost);
                if (cost <= RunInfo.Instance.CurrentEnergy &&
                    card.CanPlayByRules(out _) &&
                    card.HasPlayableTarget())
                {
                    return true;
                }
            }

            return false;
        }

        private bool HasPendingPlayerAttack()
        {
            HexClickPlayerController controller = HexClickPlayerController.instance;
            return controller.ToAttack.Count > 0 || controller.isAttacking;
        }

        private bool HasReachableMove()
        {
            if (!CanPlayerMove)
                return false;

            if (IsPlayerMovementBlocked)
                return false;

            if (RunInfo.Instance.CurrentSteps <= 0)
                return false;

            List<Vector2Int> blockers = entities
                .Where(entity => entity != null && entity.entityType != EntityType.Player)
                .Select(entity => entity.positionRowCol)
                .ToList();

            Dictionary<Vector2Int, int> distanceMap =
                HexGridManager.Instance.CalculateDistanceMap(
                    player.positionRowCol,
                    blockers,
                    includeElevationCosts: true);

            return distanceMap.Values.Any(distance =>
                distance > 0 && distance <= RunInfo.Instance.CurrentSteps);
        }
        
        
        private void InitializeDeckAndGrid()
        {
            Deck.Instance.UpdateDeck();
            _grid = HexGridManager.Instance;
        }

        private void SetupTurnsLeft(EncounterData encounter)
        {
            turnsLeft = encounter.TurnsLeft;
            TurnsLeftManager.ResetTurns(turnsLeft);
        }
        
        private void SetupEntities()
        {
            entities.Clear();
            entities.Add(player);

            
            entities.ForEach(e =>
            {
                if (e.Health <= 0)
                {
                    e.Die();
                }
            });
            
            entities.RemoveAll(e => e.Health <= 0);
            
            int numNormalEnemy = 0;
            int numHardEnemy = 0;
            int numBossEnemy = 0;

            foreach (string enemyEntry in encounterData.enemies)
            {
                EnemiesData.EnemyEntry enemy = enemiesData.Get(enemyEntry);
                if (enemy != null)
                {
                    if (enemy.enemyType == EnemyType.Normal)
                        numNormalEnemy += 1;
                    if (enemy.enemyType == EnemyType.Hard)
                        numHardEnemy += 1;
                    if (enemy.enemyType == EnemyType.Boss)
                        numBossEnemy += 1;
                }
                else
                {
                    Debug.Log("Could not fine enemy: " + enemyEntry);
                }
                    

            }

            Debug.Log(random);
            List<Vector2Int> boardPositions = GetOrderedBoardPositions();

            player.positionRowCol = ChoosePlayerSpawn(boardPositions);
            PlayerStartPosition = player.positionRowCol;
            List<Vector2Int> spawnSpots = ChooseEnemySpawns(boardPositions, player.positionRowCol);

            entities.AddRange(SpawnEncounter(spawnSpots));
            ApplyEnemyHealthScaling();
            SpawnActivePassiveEntities();

            // Not enough spawn spots
            if (numNormalEnemy > 0 || numHardEnemy > 0 || numBossEnemy > 0)
            {
                Debug.Log("Not enough spawn spots");
            }
            Debug.Log("Player position: " + player.positionRowCol);
            
            Debug.Log("Player is in " + entities
                .Contains(player));
            
            _enemyPlanningPositions.Clear();
        }

        // A spawn painted on the board's map wins. Otherwise pick any tile that leaves room for every
        // enemy to start the map's enemy distance away. If no tile does, pick from the roomiest ones.
        private Vector2Int ChoosePlayerSpawn(List<Vector2Int> boardPositions)
        {
            if (_board != null && _board.PlayerSpawns.Count > 0)
                return _board.PlayerSpawns[random.Next(_board.PlayerSpawns.Count)];

            int enemyCount = encounterData.enemies.Count;
            List<Vector2Int> validPlayerPositions = new();
            int mostRoom = -1;

            foreach (Vector2Int candidate in boardPositions)
            {
                Dictionary<Vector2Int, int> distances = _grid.CalculateDistanceMap(candidate, new List<Vector2Int>());
                int room = Mathf.Min(enemyCount, PaintedEnemySpots(candidate)
                    .Union(EnemySpotsInRange(boardPositions, candidate, distances))
                    .Count());

                if (room < mostRoom)
                    continue;

                if (room > mostRoom)
                {
                    validPlayerPositions.Clear();
                    mostRoom = room;
                }

                validPlayerPositions.Add(candidate);
            }

            if (validPlayerPositions.Count == 0)
                throw new Exception("The board has no tiles to start the player on.");

            if (mostRoom < enemyCount)
            {
                Debug.LogWarning($"No tile on this board has {enemyCount} tiles {EnemyMinDistance}-{EnemyMaxDistance} " +
                                 "steps away, so some enemies start outside the map's enemy distance.");
            }

            return validPlayerPositions[random.Next(validPlayerPositions.Count)];
        }

        // Enemy spawns painted on the map come first (in painted order, or shuffled). Then, for any
        // enemies left over, tiles the map's enemy distance from the player. If the board runs out of
        // those, the rest start as close to that distance as it allows.
        private List<Vector2Int> ChooseEnemySpawns(List<Vector2Int> boardPositions, Vector2Int playerPosition)
        {
            Dictionary<Vector2Int, int> playerDistances =
                _grid.CalculateDistanceMap(playerPosition, new List<Vector2Int>());
            List<Vector2Int> defaultSpots = EnemySpotsInRange(boardPositions, playerPosition, playerDistances)
                .OrderBy(_ => random.Next())
                .ToList();

            List<Vector2Int> spots = PaintedEnemySpots(playerPosition).ToList();
            if (_board != null && !_board.EnemySpawnsInOrder)
                spots = spots.OrderBy(_ => random.Next()).ToList();

            spots.AddRange(defaultSpots.Where(position => !spots.Contains(position)));

            if (spots.Count < encounterData.enemies.Count)
            {
                spots.AddRange(boardPositions
                    .Where(position => position != playerPosition &&
                                       !spots.Contains(position) &&
                                       playerDistances.TryGetValue(position, out int distance) && distance > 0)
                    .OrderBy(position => StepsOutsideEnemyDistance(playerDistances[position]))
                    .ThenBy(_ => random.Next())
                    .ToList());
            }

            return spots;
        }

        private int EnemyMinDistance => _board?.EnemyMinDistance ?? BoardMapData.DefaultEnemyMinDistance;

        private int EnemyMaxDistance => _board?.EnemyMaxDistance ?? BoardMapData.DefaultEnemyMaxDistance;

        private IEnumerable<Vector2Int> PaintedEnemySpots(Vector2Int playerPosition)
        {
            if (_board == null)
                return Enumerable.Empty<Vector2Int>();

            return _board.EnemySpawns.Where(position => position != playerPosition);
        }

        private IEnumerable<Vector2Int> EnemySpotsInRange(
            List<Vector2Int> boardPositions,
            Vector2Int playerPosition,
            Dictionary<Vector2Int, int> playerDistances)
        {
            return boardPositions.Where(position =>
                position != playerPosition &&
                playerDistances.TryGetValue(position, out int distance) &&
                distance >= EnemyMinDistance &&
                distance <= EnemyMaxDistance);
        }

        private int StepsOutsideEnemyDistance(int distance)
        {
            if (distance < EnemyMinDistance)
                return EnemyMinDistance - distance;

            return Mathf.Max(0, distance - EnemyMaxDistance);
        }

        private bool TryGetRandomEmptyHex(RandomState randomState, out Vector2Int pos)
        {
            RandomState positionRandom = randomState ?? random ?? RunInfo.NewRandom("playing");
            var empties = GetOrderedBoardPositions()
                .Where(p => !entities.Any(e => e.positionRowCol == p))
                .OrderBy(_ => positionRandom.Next())
                .ToList();

            if (empties.Count == 0)
            {
                pos = default;
                return false; 
            }

            pos = empties[0];
            return true;
        }

        private List<Vector2Int> GetOrderedBoardPositions()
        {
            return HexGridManager.Instance.BoardDictionary.Keys
                .OrderBy(p => p.x)
                .ThenBy(p => p.y)
                .ToList();
        }

        private List<AbstractEntity> SpawnEncounter(List<Vector2Int> positions)
        {
            List<AbstractEntity> encounter = new List<AbstractEntity>();
            Debug.Log("Positions count " + positions.Count + " enemies: " + encounterData.enemies.Count);

            if (positions.Count < encounterData.enemies.Count)
            {
                throw new Exception("Not enough spawn spots"); // TODO: Handle this
            }
            
            for (int i = 0; i < encounterData.enemies.Count; i++)
            {
                string enemy = encounterData.enemies[i];
                Vector2Int position = positions[i];
                Debug.Log("enemy: " + enemy);
                EnemiesData.EnemyEntry enemyEntry = enemiesData.Get(enemy);
                if (enemyEntry == null)
                {
                    Debug.LogError($"Encounter references unknown enemy '{enemy}'.");
                    continue;
                }

                AbstractEntity abstractEntity = SpawnEntity(enemyEntry, position, false);
                if (abstractEntity != null)
                    encounter.Add(abstractEntity);
                
            }
            return encounter;
        }

        private AbstractEntity SpawnEntity(
            EnemiesData.EnemyEntry enemyEntry,
            Vector2Int position,
            bool placeOnBoardImmediately)
        {
            AbstractEntity abstractEntity = enemiesData.Spawn(enemyEntry, GoList.GetValue("board_container").transform);
            if (abstractEntity == null)
                return null;

            abstractEntity.positionRowCol = position;
            abstractEntity.Health = abstractEntity.initialHealth;
            if (placeOnBoardImmediately)
            {
                abstractEntity.MoveEntity(position);
                SnapToLerpTarget(abstractEntity);
            }

            return abstractEntity;
        }

        // LerpPosition.Start() resets its target to wherever the object is on its first frame. An entity
        // spawned mid-fight hasn't had that frame yet, so it would stay where it was created (the board's
        // origin) instead of going to its tile. Putting it on its target first makes Start keep that spot.
        private static void SnapToLerpTarget(AbstractEntity entity)
        {
            LerpPosition lerpPosition = entity.GetComponent<LerpPosition>();
            if (lerpPosition == null)
                return;

            if (lerpPosition.isLocal)
            {
                entity.transform.localPosition = lerpPosition.targetLocation;
                entity.transform.localRotation = lerpPosition.targetRotation;
            }
            else
            {
                entity.transform.position = lerpPosition.targetLocation;
                entity.transform.rotation = lerpPosition.targetRotation;
            }
        }

        private int EnemyScalingSteps()
        {
            return Mathf.Max(0, MapProgressLayer - enemyScalingStartLayer + 1);
        }

        private float EnemyHealthMultiplier()
        {
            return 1f + EnemyScalingSteps() * enemyHealthScalePerMapLayer;
        }

        private float EnemyDamageMultiplier()
        {
            return 1f + EnemyScalingSteps() * enemyDamageScalePerMapLayer;
        }

        private void ApplyEnemyHealthScaling()
        {
            float multiplier = EnemyHealthMultiplier();
            if (Mathf.Approximately(multiplier, 1f))
                return;

            foreach (AbstractEntity entity in entities)
            {
                ApplyEnemyHealthScaling(entity, multiplier);
            }
        }

        private void ApplyEnemyHealthScaling(AbstractEntity entity)
        {
            ApplyEnemyHealthScaling(entity, EnemyHealthMultiplier());
        }

        private void ApplyEnemyHealthScaling(AbstractEntity entity, float multiplier)
        {
            // Neutrals keep their health: they used to be a separate entity class that never scaled.
            if (entity is not NonPlayerEntity ||
                entity.entityType != EntityType.Enemy ||
                Mathf.Approximately(multiplier, 1f))
                return;

            entity.initialHealth = ScaleEnemyFloat(entity.initialHealth, multiplier);
            entity.Health = entity.initialHealth;
        }

        public List<AbstractCardEvent> ApplyEnemyDamageScaling(List<AbstractCardEvent> events)
        {
            float multiplier = EnemyDamageMultiplier();
            if (Mathf.Approximately(multiplier, 1f))
                return events;

            foreach (AbstractCardEvent cardEvent in events)
            {
                if (cardEvent is AttackCardEvent attackCardEvent)
                {
                    attackCardEvent.amount = ScaleEnemyInt(attackCardEvent.amount, multiplier);
                }
            }

            return events;
        }

        private float ScaleEnemyFloat(float amount, float multiplier)
        {
            if (amount <= 0f)
                return amount;

            return Mathf.Max(1f, Mathf.Round(amount * multiplier));
        }

        private int ScaleEnemyInt(int amount, float multiplier)
        {
            if (amount <= 0)
                return amount;

            return Mathf.Max(1, Mathf.RoundToInt(amount * multiplier));
        }
        
        [Header("Default Board (encounters without maps)")]
        [SerializeField] private int initialMapRadius = 2;
        [SerializeField] private string generatedTileType = "basic";
        [SerializeField, Min(0.001f)] private float tileHeightNoiseScale = 0.001f;

        private GeneratedBoard _board;

        // Where the player started this fight.
        public Vector2Int PlayerStartPosition { get; private set; }

        // The encounter owns the board: every fight rebuilds it from the encounter's map and seed,
        // so a resumed fight gets the same board it started with.
        private void SetupInitialTiles()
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
        }

        // Environment passives flip the background when they're added, and they already use the
        // map's background colors. With no passives, flip it here so the map's colors show.
        private void ApplyBoardBackground()
        {
            if (SpawnBG.instance == null || !SpawnBG.instance.HasBoardColors)
                return;

            if (EnvironmentManager.instance != null && EnvironmentManager.instance.GetPassiveEntries().Count > 0)
                return;

            SpawnBG.instance.SetColorAnimation();
        }

        private BoardMapData SelectEncounterBoard(int seed)
        {
            if (encounterData == null)
                return null;

            // Normally already picked in EncounterData.CreateRuntimeCopy. This only covers
            // encounters that didn't go through it.
            encounterData.SelectedBoard ??= encounterData.PickBoard(new RandomState(seed));
            return encounterData.SelectedBoard;
        }

        private void RestoreOrInitializeTileCountdownStates()
        {
            _tileCountdownStates.Clear();

            if (_loadedTileCountdownStates != null)
            {
                foreach (TileCountdownSaveData saveData in _loadedTileCountdownStates)
                {
                    if (!TryGetTileCountdownEffect(saveData.position, out _))
                        continue;

                    _tileCountdownStates[saveData.position] = new TileCountdownRuntimeState
                    {
                        turnsRemaining = saveData.turnsRemaining,
                        exploded = saveData.exploded,
                        iconCleared = saveData.iconCleared
                    };
                }

                _loadedTileCountdownStates = null;
            }

            SynchronizeTileCountdownStates();
            ApplyAllTileCountdownIcons();
        }

        private void SynchronizeTileCountdownStates()
        {
            if (HexGridManager.Instance == null)
                return;

            List<Vector2Int> stalePositions = new List<Vector2Int>();
            foreach (Vector2Int position in _tileCountdownStates.Keys)
            {
                if (!TryGetTileCountdownEffect(position, out _))
                    stalePositions.Add(position);
            }

            foreach (Vector2Int stalePosition in stalePositions)
            {
                _tileCountdownStates.Remove(stalePosition);
            }

            foreach (KeyValuePair<Vector2Int, string> boardTile in HexGridManager.Instance.BoardDictionary)
            {
                if (!TileData.tiles.TryGetValue(boardTile.Value, out TileEntry tile) || tile.countdownEffect == null)
                    continue;

                if (!_tileCountdownStates.ContainsKey(boardTile.Key))
                {
                    _tileCountdownStates[boardTile.Key] = new TileCountdownRuntimeState
                    {
                        turnsRemaining = tile.countdownEffect.startTurns
                    };
                }
            }
        }

        private void ApplyAllTileCountdownIcons()
        {
            foreach (Vector2Int position in _tileCountdownStates.Keys.ToList())
            {
                ApplyTileCountdownIcon(position);
            }
        }

        private void ApplyTileCountdownIcon(Vector2Int position)
        {
            RefreshTileIcon(position);
        }

        private bool TryGetTileCountdownEffect(Vector2Int position, out TileCountdownEffect countdownEffect)
        {
            countdownEffect = null;

            if (HexGridManager.Instance == null ||
                !HexGridManager.Instance.BoardDictionary.TryGetValue(position, out string tileId) ||
                !TileData.tiles.TryGetValue(tileId, out TileEntry tile))
            {
                return false;
            }

            countdownEffect = tile.countdownEffect;
            return countdownEffect != null;
        }

        private void TickTileCountdowns()
        {
            SynchronizeTileCountdownStates();

            foreach (Vector2Int position in _tileCountdownStates.Keys.ToList())
            {
                if (!TryGetTileCountdownEffect(position, out TileCountdownEffect countdownEffect) ||
                    !_tileCountdownStates.TryGetValue(position, out TileCountdownRuntimeState state))
                {
                    continue;
                }

                if (state.iconCleared)
                    continue;

                if (state.exploded)
                {
                    state.iconCleared = true;
                    ApplyTileCountdownIcon(position);
                    continue;
                }

                state.turnsRemaining--;

                if (state.turnsRemaining <= 0)
                {
                    state.turnsRemaining = 0;
                    state.exploded = true;
                    PlayTileCountdownExplosionFx(position);
                    DamageEntities(position, countdownEffect.explosionDamage, null);
                }

                ApplyTileCountdownIcon(position);
            }
        }

        private void PlayTileCountdownExplosionFx(Vector2Int position)
        {
            if (FXManager.Instance == null)
                return;
            
            Debug.Log("Playing countdown explosive effect");
            Vector3 spawnPosition = HexGridManager.GetHexCenter(position.x, position.y);
            if (HexGridManager.Instance != null &&
                HexGridManager.Instance._hexObjects.TryGetValue(position, out GameObject hexObject) &&
                hexObject != null)
            {
                spawnPosition = hexObject.transform.position;
            }

            FXManager.Instance.TryPlay("NukeExplosionFire", spawnPosition);
        }

        private List<TileCountdownSaveData> CaptureTileCountdownStates()
        {
            SynchronizeTileCountdownStates();

            List<TileCountdownSaveData> saveData = new List<TileCountdownSaveData>();
            foreach (KeyValuePair<Vector2Int, TileCountdownRuntimeState> kvp in _tileCountdownStates)
            {
                saveData.Add(new TileCountdownSaveData
                {
                    position = kvp.Key,
                    turnsRemaining = kvp.Value.turnsRemaining,
                    exploded = kvp.Value.exploded,
                    iconCleared = kvp.Value.iconCleared
                });
            }

            return saveData;
        }

        public bool CanPlaceBattleTile(
            string definitionId,
            Vector2Int position,
            AbstractEntity owner,
            bool replaceExisting = true)
        {
            return BattleTileData.TryGet(definitionId, out _) &&
                   owner != null &&
                   owner.Health > 0 &&
                   entities.Contains(owner) &&
                   IsBoardHex(position) &&
                   (replaceExisting || !_battleTiles.ContainsKey(position));
        }

        public bool TryPlaceBattleTile(
            string definitionId,
            Vector2Int position,
            AbstractEntity owner,
            int power = -1,
            bool replaceExisting = true)
        {
            if (!CanPlaceBattleTile(definitionId, position, owner, replaceExisting) ||
                !BattleTileData.TryGet(definitionId, out BattleTileDefinition definition))
            {
                return false;
            }

            int resolvedPower = power < 0 ? definition.DefaultPower : power;
            _battleTiles[position] = new BattleTileInstance(
                definitionId,
                position,
                owner,
                resolvedPower,
                definition.DefaultTriggerCount);
            RefreshTileIcon(position);
            return true;
        }

        public bool TryGetBattleTile(Vector2Int position, out BattleTileInstance battleTile)
        {
            return _battleTiles.TryGetValue(position, out battleTile);
        }

        public bool HasBattleTile(Vector2Int position)
        {
            return _battleTiles.ContainsKey(position);
        }

        public bool RemoveBattleTile(Vector2Int position)
        {
            if (!_battleTiles.Remove(position))
                return false;

            RefreshTileIcon(position);
            return true;
        }

        public int RemoveBattleTilesOwnedBy(AbstractEntity owner)
        {
            if (owner == null)
                return 0;

            List<Vector2Int> ownedPositions = _battleTiles
                .Where(entry => entry.Value.Owner == owner)
                .Select(entry => entry.Key)
                .ToList();

            foreach (Vector2Int position in ownedPositions)
            {
                _battleTiles.Remove(position);
                RefreshTileIcon(position);
            }

            return ownedPositions.Count;
        }

        public void ClearBattleTiles()
        {
            List<Vector2Int> positions = _battleTiles.Keys.ToList();
            _battleTiles.Clear();

            foreach (Vector2Int position in positions)
            {
                RefreshTileIcon(position);
            }
        }

        private void TriggerBattleTileLand(Vector2Int position, AbstractEntity enteringEntity)
        {
            if (!_battleTiles.TryGetValue(position, out BattleTileInstance battleTile))
                return;

            if (!BattleTileData.TryGet(battleTile.DefinitionId, out BattleTileDefinition definition) ||
                battleTile.Owner == null ||
                battleTile.Owner.Health <= 0)
            {
                RemoveBattleTile(position);
                return;
            }

            if (!battleTile.CanTrigger)
                return;

            BattleTileTriggerContext context = new BattleTileTriggerContext(this, battleTile, enteringEntity);
            List<AbstractCardEvent> events = definition.CreateLandEvents(context);
            if (events.Count == 0)
                return;

            battleTile.ConsumeTrigger();
            if (!battleTile.CanTrigger)
                RemoveBattleTile(position);

            CardEventPipeline.Activate(events, battleTile.Owner);
        }

        private void RemoveBattleTilesForDeadOwner(AbstractEntity owner)
        {
            if (owner == null)
                return;

            List<Vector2Int> positions = _battleTiles
                .Where(entry =>
                    entry.Value.Owner == owner &&
                    (!BattleTileData.TryGet(entry.Value.DefinitionId, out BattleTileDefinition definition) ||
                     definition.RemoveWhenOwnerDies))
                .Select(entry => entry.Key)
                .ToList();

            foreach (Vector2Int position in positions)
            {
                _battleTiles.Remove(position);
                RefreshTileIcon(position);
            }
        }

        private void RestoreBattleTiles()
        {
            if (_loadedBattleTileStates == null)
                return;

            foreach (BattleTileSaveData saveData in _loadedBattleTileStates)
            {
                if (saveData == null ||
                    saveData.ownerEntityIndex < 0 ||
                    saveData.ownerEntityIndex >= entities.Count ||
                    saveData.remainingTriggers == 0 ||
                    !BattleTileData.TryGet(saveData.definitionId, out _) ||
                    !IsBoardHex(saveData.position))
                {
                    continue;
                }

                AbstractEntity owner = entities[saveData.ownerEntityIndex];
                if (owner == null || owner.Health <= 0)
                    continue;

                _battleTiles[saveData.position] = new BattleTileInstance(
                    saveData.definitionId,
                    saveData.position,
                    owner,
                    saveData.power,
                    saveData.remainingTriggers);
                RefreshTileIcon(saveData.position);
            }

            _loadedBattleTileStates = null;
        }

        private List<BattleTileSaveData> CaptureBattleTiles()
        {
            List<BattleTileSaveData> saveData = new List<BattleTileSaveData>();
            foreach (KeyValuePair<Vector2Int, BattleTileInstance> entry in _battleTiles
                         .OrderBy(entry => entry.Key.x)
                         .ThenBy(entry => entry.Key.y))
            {
                BattleTileInstance tile = entry.Value;
                int ownerIndex = entities.IndexOf(tile.Owner);
                if (ownerIndex < 0 || tile.Owner == null || tile.Owner.Health <= 0)
                    continue;

                saveData.Add(new BattleTileSaveData
                {
                    position = entry.Key,
                    definitionId = tile.DefinitionId,
                    ownerEntityIndex = ownerIndex,
                    power = tile.Power,
                    remainingTriggers = tile.RemainingTriggers
                });
            }

            return saveData;
        }

        private void RefreshTileIcon(Vector2Int position)
        {
            if (HexGridManager.Instance == null)
                return;

            if (_battleTiles.TryGetValue(position, out BattleTileInstance battleTile) &&
                BattleTileData.TryGet(battleTile.DefinitionId, out BattleTileDefinition definition))
            {
                HexGridManager.Instance.SetHexIcon(position, definition.Icon);
                return;
            }

            if (TryGetTileCountdownEffect(position, out TileCountdownEffect countdownEffect) &&
                _tileCountdownStates.TryGetValue(position, out TileCountdownRuntimeState countdownState))
            {
                string countdownIcon = countdownState.iconCleared
                    ? countdownEffect.inactiveIcon
                    : countdownState.exploded
                        ? countdownEffect.explosionIcon
                        : countdownEffect.IconForTurnsRemaining(countdownState.turnsRemaining);
                HexGridManager.Instance.SetHexIcon(position, countdownIcon);
                return;
            }

            string icon = "none";
            if (HexGridManager.Instance.BoardDictionary.TryGetValue(position, out string tileId) &&
                TileData.tiles.TryGetValue(tileId, out TileEntry tile))
            {
                icon = tile.icon;
            }

            HexGridManager.Instance.SetHexIcon(position, icon);
        }

        private void ResetCombatTileTriggers()
        {
            _tilesUsedThisTurn.Clear();
            _tilesUsedThisCombat.Clear();
            _temporaryCardPlayRestrictions.Clear();
            _combatCardPlayRestrictions.Clear();
            _playerMovementBlockedThisTurn = false;
            _playerMovementBlockedThisCombat = false;
            PlayerMovesThisTurn = 0;
            _cardRestrictionVersion++;
            UpdateAllTileDisableVisuals();
        }

        public void ResetTurnTileTriggers()
        {
            _tilesUsedThisTurn.Clear();
            _temporaryCardPlayRestrictions.Clear();
            _playerMovementBlockedThisTurn = false;
            PlayerMovesThisTurn = 0;
            _cardRestrictionVersion++;
            UpdateAllTileDisableVisuals();
        }

        public bool IsPlayerMovementBlockedThisTurn => _playerMovementBlockedThisTurn;
        public bool IsPlayerMovementBlockedThisCombat => _playerMovementBlockedThisCombat;
        public bool IsPlayerMovementBlocked => _playerMovementBlockedThisTurn || _playerMovementBlockedThisCombat;

        public void BlockPlayerMovementForTurn()
        {
            _playerMovementBlockedThisTurn = true;
            AddTemporaryCardPlayRestriction(
                new GeneratedEventCardPlayRestriction(
                    RestrictedCardEventKind.Movement,
                    "Cannot move this turn."));
            RefreshPlayerMovementBlocked();
        }

        public void BlockPlayerMovementForCombat()
        {
            _playerMovementBlockedThisCombat = true;
            AddCombatCardPlayRestriction(
                new GeneratedEventCardPlayRestriction(
                    RestrictedCardEventKind.Movement,
                    "Cannot move this combat."));
            RefreshPlayerMovementBlocked();
        }

        private void RefreshPlayerMovementBlocked()
        {
            if (RunInfo.Instance != null)
                RunInfo.Instance.CurrentSteps = 0;

            HexClickPlayerController.instance?.UpdateMovableParticles(this);
            Deck.Instance?.MarkPlayabilityDirty();
        }

        public void AddTemporaryCardPlayRestriction(ICardPlayRestriction restriction)
        {
            AddCardPlayRestriction(restriction, _temporaryCardPlayRestrictions);
        }

        public void AddCombatCardPlayRestriction(ICardPlayRestriction restriction)
        {
            AddCardPlayRestriction(restriction, _combatCardPlayRestrictions);
        }

        private void AddCardPlayRestriction(
            ICardPlayRestriction restriction,
            List<ICardPlayRestriction> restrictionList)
        {
            if (restriction == null)
                return;

            restrictionList.Add(restriction);
            _cardRestrictionVersion++;
            Deck.Instance?.MarkPlayabilityDirty();
        }

        public List<ICardPlayRestriction> GetActiveCardPlayRestrictions()
        {
            List<ICardPlayRestriction> restrictions = new List<ICardPlayRestriction>();

            if (player?.statusManager != null)
            {
                foreach (AbstractStatus status in player.statusManager.statusList)
                {
                    if (status is ICardPlayRestriction restriction)
                        restrictions.Add(restriction);
                }
            }

            restrictions.AddRange(_temporaryCardPlayRestrictions);
            restrictions.AddRange(_combatCardPlayRestrictions);
            return restrictions;
        }

        public int GetCardPlayRestrictionSignature()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + PlayerMovesThisTurn;
                hash = hash * 31 + _cardRestrictionVersion;

                if (player?.statusManager != null)
                {
                    foreach (AbstractStatus status in player.statusManager.statusList)
                    {
                        if (status is not ICardPlayRestriction)
                            continue;

                        hash = hash * 31 + status.GetType().GetHashCode();
                        hash = hash * 31 + status.Amount;
                    }
                }

                return hash;
            }
        }

        public void TriggerPlayerTileLand(Vector2Int position, AbstractEntity entity)
        {
            if (entity == null || entity.entityType != EntityType.Player)
                return;

            TriggerBattleTileLand(position, entity);
            if (entity == null || entity.Health <= 0)
                return;

            string tileId = HexGridManager.Instance.HexType(position);
            if (!TileData.tiles.TryGetValue(tileId, out TileEntry tile))
                return;

            if (!CanTriggerTile(position, tile))
                return;

            if (!tile.triggerEvents.Keys.Contains(TriggerEventTime.Land))
                return;
            
            MarkTileTriggered(position, tile);
            TileContext context = new TileContext(position, tileId, entity, false);
            CardEventPipeline.Activate(tile.triggerEvents[TriggerEventTime.Land].Invoke(context), entity);
        }
        
        public void TriggerPlayerTileStart(Vector2Int position, AbstractEntity entity)
        {
            if (entity == null || entity.entityType != EntityType.Player)
                return;

            string tileId = HexGridManager.Instance.HexType(position);
            if (!TileData.tiles.TryGetValue(tileId, out TileEntry tile))
                return;

            if (!CanTriggerTile(position, tile))
                return;

            if (!tile.triggerEvents.Keys.Contains(TriggerEventTime.StartTurn))
                return;
            
            MarkTileTriggered(position, tile);
            TileContext context = new TileContext(position, tileId, entity, false);
            CardEventPipeline.Activate(tile.triggerEvents[TriggerEventTime.StartTurn].Invoke(context), entity);
        }
        
        public void TriggerPlayerTileEnd(Vector2Int position, AbstractEntity entity)
        {
            if (entity == null || entity.entityType != EntityType.Player)
                return;

            string tileId = HexGridManager.Instance.HexType(position);
            if (!TileData.tiles.TryGetValue(tileId, out TileEntry tile))
                return;

            if (!CanTriggerTile(position, tile))
                return;

            if (!tile.triggerEvents.Keys.Contains(TriggerEventTime.EndTurn))
                return;
            
            MarkTileTriggered(position, tile);
            TileContext context = new TileContext(position, tileId, entity, false);
            CardEventPipeline.Activate(tile.triggerEvents[TriggerEventTime.EndTurn].Invoke(context), entity);
        }

        public bool CanTriggerTile(Vector2Int position, TileEntry tile)
        {
            return tile.triggerLimit switch
            {
                TileTriggerLimit.OncePerTurn => !_tilesUsedThisTurn.Contains(position),
                TileTriggerLimit.OncePerCombat => !_tilesUsedThisCombat.Contains(position),
                _ => true
            };
        }

        public void MarkTileTriggered(Vector2Int position, TileEntry tile)
        {
            if (tile.triggerLimit == TileTriggerLimit.OncePerTurn)
                _tilesUsedThisTurn.Add(position);
            else if (tile.triggerLimit == TileTriggerLimit.OncePerCombat)
                _tilesUsedThisCombat.Add(position);
            else
                return;

            UpdateTileDisableVisual(position);
        }

        private void UpdateAllTileDisableVisuals()
        {
            if (HexGridManager.Instance == null)
                return;

            foreach (Vector2Int position in HexGridManager.Instance.BoardDictionary.Keys)
            {
                UpdateTileDisableVisual(position);
            }
        }

        private void UpdateTileDisableVisual(Vector2Int position)
        {
            if (HexGridManager.Instance == null ||
                !HexGridManager.Instance.BoardDictionary.ContainsKey(position) ||
                !HexGridManager.Instance._hexObjects.TryGetValue(position, out GameObject hexObject) ||
                hexObject == null)
            {
                return;
            }

            GOList goList = hexObject.GetComponent<GOList>();
            if (goList == null)
                goList = hexObject.GetComponentInChildren<GOList>(true);

            if (goList == null || !goList.HasValue("Disable"))
                return;

            GameObject disableObject = goList.GetValue("Disable");
            if (disableObject == null)
                return;

            EaseColor easeColor = disableObject.GetComponent<EaseColor>();
            if (easeColor == null)
                easeColor = disableObject.GetComponentInChildren<EaseColor>(true);

            if (easeColor == null)
                return;

            disableObject.SetActive(true);
            Color color = easeColor.targetColor;
            color.a = IsTileDisabled(position) ? disabledTileOpacity : 0f;
            easeColor.SendToColor(color);
        }

        private bool IsTileDisabled(Vector2Int position)
        {
            string tileId = HexGridManager.Instance.HexType(position);
            if (!TileData.tiles.TryGetValue(tileId, out TileEntry tile))
                return false;

            return tile.triggerLimit switch
            {
                TileTriggerLimit.OncePerTurn => _tilesUsedThisTurn.Contains(position),
                TileTriggerLimit.OncePerCombat => _tilesUsedThisCombat.Contains(position),
                _ => false
            };
        }

        private void SetupUI()
        {
            // gameUI.GetComponent<LerpPosition>().targetLocation = new Vector2(0, 0);
        }

        private void SetupPlayerHand()
        {
            Deck.Instance.DiscardHand();
        }

        private void SpawnEncounterEnvironmentPassives()
        {
            if (encounterData?.environmentPassives == null || EnvironmentManager.instance == null)
                return;

            foreach (string passiveName in encounterData.environmentPassives)
            {
                if (string.IsNullOrWhiteSpace(passiveName))
                    continue;

                if (!PassiveData.TryGetPassiveEntry(passiveName, out var passiveEntry))
                {
                    Debug.LogError($"Encounter references unknown environment passive: {passiveName}");
                    continue;
                }

                AddEnvironmentPassive(passiveEntry, false);
            }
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

            if (!spawnEntities)
                return;

            if (SpawnPassiveEntities(entry))
                RefreshTurnOrderAfterEntitySpawn();
        }

        private void SpawnActivePassiveEntities()
        {
            if (EnvironmentManager.instance == null)
                return;

            foreach (PassiveEntry entry in EnvironmentManager.instance.GetPassiveEntries())
            {
                SpawnPassiveEntities(entry);
            }
        }

        private bool SpawnPassiveEntities(PassiveEntry entry)
        {
            if (entry?.EntitySpawns == null || entry.EntitySpawns.Count == 0)
                return false;

            bool spawnedAny = false;
            RandomState spawnRandom = RunInfo.NewRandom($"passive_entity_spawn:{entry.Name}");

            foreach (PassiveEntitySpawn entitySpawn in entry.EntitySpawns)
            {
                if (entitySpawn == null || entitySpawn.Count <= 0)
                    continue;

                for (int i = 0; i < entitySpawn.Count; i++)
                {
                    if (TrySpawnPassiveEntity(entitySpawn.EntityName, spawnRandom, out AbstractEntity spawnedEntity))
                    {
                        ApplyEnemyHealthScaling(spawnedEntity);
                        spawnedAny = true;
                    }
                }
            }

            return spawnedAny;
        }

        private bool TrySpawnPassiveEntity(string entityName, RandomState spawnRandom, out AbstractEntity spawnedEntity)
        {
            spawnedEntity = null;

            if (string.IsNullOrWhiteSpace(entityName))
                return false;

            if (enemiesData == null)
            {
                Debug.LogError($"Cannot spawn passive entity '{entityName}' because enemiesData is not set.");
                return false;
            }

            EnemiesData.EnemyEntry enemyEntry = enemiesData.Get(entityName);
            if (enemyEntry == null)
            {
                Debug.LogError($"Passive references unknown entity '{entityName}'.");
                return false;
            }

            if (!TryGetRandomEmptyHex(spawnRandom, out Vector2Int position))
            {
                Debug.LogWarning($"No empty hex available to spawn passive entity '{entityName}'.");
                return false;
            }

            spawnedEntity = SpawnEntity(enemyEntry, position, true);
            if (spawnedEntity != null)
                entities.Add(spawnedEntity);

            return spawnedEntity != null;
        }

        /// <summary>
        /// Spawns an ally from the enemies database on a tile during a fight. It joins the other allies in
        /// the turn order, so it acts at the end of the player's turn. Fails when the name isn't an ally in
        /// the database, or the tile isn't on the board or already has someone standing on it.
        /// </summary>
        public bool TrySpawnAlly(string allyName, Vector2Int position, out AbstractEntity ally)
        {
            ally = null;

            if (enemiesData == null)
            {
                Debug.LogError($"Cannot spawn ally '{allyName}' because enemiesData is not set.");
                return false;
            }

            EnemiesData.EnemyEntry entry = enemiesData.Get(allyName);
            if (entry == null)
            {
                Debug.LogError($"Cannot spawn ally '{allyName}': there's no entry with that name in the enemies database.");
                return false;
            }

            if (entry.side != EnemiesData.Side.Ally)
            {
                Debug.LogError($"Cannot spawn '{allyName}' as an ally: its side in the enemies database is {entry.side}, not Ally.");
                return false;
            }

            if (!CanSpawnOn(position))
                return false;

            ally = SpawnEntity(entry, position, true);
            if (ally == null)
                return false;

            entities.Add(ally);
            RefreshTurnOrderAfterEntitySpawn();
            return true;
        }

        /// <summary>
        /// Every living ally spawned from the named enemies database entry (like "Turret") takes an extra
        /// turn right now, one after another in turn order. It still takes its own turn later. Each plans
        /// against the board as it is, so it does what its intent showed. The player can't act until
        /// they're all done. Allies triggered while others are still going join the end of the line.
        /// </summary>
        public void TriggerAllies(string allyName)
        {
            foreach (NonPlayerEntity ally in LivingNonPlayersInTurnOrder())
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
            AbstractEntity cameraEntityBefore = cameraFollowEntity;

            while (_alliesToTrigger.Count > 0)
            {
                NonPlayerEntity ally = _alliesToTrigger.Dequeue();
                if (ally == null || ally.Health <= 0 || ally.behavior == null || !entities.Contains(ally))
                    continue;

                if (!Manager.IsCurrent<PlayingState>() || _finishCoroutine != null || CheckForFinish() != "none")
                    break;

                // Nothing to do (say, no one in its line): skip it without moving the camera over.
                PlanEnemyNextTurn(ally, showIntent: true, actingNow: true);
                if (ally.plannedAction == null || ally.plannedAction.Count == 0)
                    continue;

                cameraFollowEntity = ally;
                RefreshSelectedEntityCircle();

                yield return new WaitForSeconds(0.25f * (1 / GameSettings.AnimationSpeed));
                yield return ally.behavior.MakeTurn();
                ally.ClearNextTurnActionPreviews();

                // Plan its real turn again, so its intent shows what it'll do at the end of the player's turn.
                if (ally != null && ally.Health > 0)
                    PlanEnemyNextTurn(ally, showIntent: IsPlayerTurnActive());
            }

            _alliesToTrigger.Clear();
            _triggerAlliesCoroutine = null;

            if (!Manager.IsCurrent<PlayingState>())
                yield break;

            cameraFollowEntity = cameraEntityBefore != null ? cameraEntityBefore : player;
            RefreshSelectedEntityCircle();

            // The allies may have killed the last enemy (or something killed the player).
            CaptureFinish();
            if (_finishCoroutine != null || !Manager.IsCurrent<PlayingState>())
                yield break;

            if (inputWasAllowed && IsPlayerTurnActive())
                AllowUserInput = true;
        }

        // A board tile (not a wall or a hole) that no living entity stands on.
        public bool CanSpawnOn(Vector2Int position)
        {
            if (!IsBoardHex(position) || _grid.IsWall(position))
                return false;

            return !entities.Any(entity => entity != null && entity.Health > 0 && entity.positionRowCol == position);
        }

        private void RefreshTurnOrderAfterEntitySpawn()
        {
            RebuildTurnOrder();
            _currentTurnIndex = Mathf.Clamp(_currentTurnIndex, -1, _turnOrder.Count - 1);
            turnIndicatorManager.Rebuild(entities, _turnOrder);

            if (_currentTurnIndex >= 0)
                turnIndicatorManager.SetCurrentTurn(_turnOrder, entities, _currentTurnIndex);

            _enemyPlanningPositions.Clear();
            foreach (NonPlayerEntity enemy in LivingNonPlayersInTurnOrder())
            {
                if (IsMovePhaseActive)
                    PrePlanEnemyNextTurn(enemy, true);
                else
                    PlanEnemyNextTurn(enemy, IsPlayerTurnActive());
            }
        }

        private void EnableTileHovers()
        {
            foreach (Transform tile in HexGridManager.Instance.grid.transform)
            {
                tile.GetComponent<TileHover>().activeHover = true;
            }
        }

        public void MoveEntitiesOut()
        {
            PruneDestroyedEntities();

            foreach (AbstractEntity entity in entities)
            {
                if (entity == null)
                    continue;

                LerpPosition lerpPosition = entity.GetComponent<LerpPosition>();
                if (lerpPosition == null)
                    continue;

                lerpPosition.targetLocation += new Vector3(0, -750);
            }
        }
        public void MoveEntitiesIn()
        {
            PruneDestroyedEntities();

            foreach (AbstractEntity entity in entities)
            {
                if (entity == null)
                    continue;

                LerpPosition lerpPosition = entity.GetComponent<LerpPosition>();
                if (lerpPosition == null)
                    continue;

                lerpPosition.targetLocation += new Vector3(0, 750);
            }
        }

        private void PruneDestroyedEntities()
        {
            entities.RemoveAll(entity => entity == null);
        }

        public override void Exit()
        {
            UnsubscribeFromRunInfoEvents();
            EndCameraFollow();
            cameraFollowEntity = null;
            RefreshSelectedEntityCircle();
            ClearBattleTiles();
            // Drop the map's colors first, so clearing passives below returns the background to
            // the normal colors. The board itself is cleared at the end of Exit.
            HexGridManager.Instance?.SetColorScheme(null);
            SpawnBG.instance?.SetBoardColors(null);
            PlayWindowOutSound();
            playingHealth.targetLocation = new Vector3(0, -600, 0);
            
            playingUI.SetScale(new Vector3(2, 2, 2));
            OnAllPhasesEnd();
            player.transform.SetParent(this.transform);
            
            EnvironmentManager.instance.ClearPassives();
            
            HexGridManager.Instance.UnregisterHexClickCallback(HexClickPlayerController.StaticHexClickCallback);
            
            player.Shield = 0;
            player.statusManager?.ClearStatuses();
            BattleStats.ResetStatsBattle();
            
            Debug.Log("Exiting Play State");
            Deck.Instance.DiscardHand();
            PruneDestroyedEntities();
            List<AbstractEntity> toRemove = new List<AbstractEntity>();
            // TurnIndicator.SendToLocation(new Vector3(0, 200, 0));

            foreach (AbstractEntity entity in entities)
            {
                if (entity != null && entity != player)
                {
                    toRemove.Add(entity);
                }
            }

            foreach (AbstractEntity entity in toRemove)
            {
                entities.Remove(entity);
                if (entity != null)
                    Destroy(entity.gameObject);
            }

            PruneDestroyedEntities();

            // gameUI.GetComponent<LerpPosition>().targetLocation = new Vector2(0, -750);
            RunInfo.Instance.CurrentEnergy = RunInfo.Instance.MaxEnergy;

            foreach (Transform tile in HexGridManager.Instance.grid.transform)
            {
                tile.GetComponent<TileHover>().activeHover = false;
            }
            MoveEntitiesOut();
            
            foreach (Vector2Int pos in HexGridManager.Instance._hexObjects.Keys)
            {
                HexGridManager.Instance.GetWorldHexObject(pos).GetComponent<HexPreviewHandler>().ClearPreviewEvents();
            }
            
            HexClickPlayerController.instance?.ClearMovableParticles();
            HexClickPlayerController.instance?.ClearPendingAttacks();

            // Last: the cleanup above still uses the tiles, and the player was moved off the
            // board earlier in Exit, so it isn't destroyed with them. The next fight builds its
            // own board from its encounter.
            HexGridManager.Instance?.ClearBoard();
        }

        private void SubscribeToRunInfoEvents()
        {
            UnsubscribeFromRunInfoEvents();

            _subscribedRunInfo = RunInfo.Instance;
            if (_subscribedRunInfo != null)
            {
                _subscribedRunInfo.CurrentStepsChanged += HandleCurrentStepsChanged;
            }
        }

        private void UnsubscribeFromRunInfoEvents()
        {
            if (_subscribedRunInfo != null)
            {
                _subscribedRunInfo.CurrentStepsChanged -= HandleCurrentStepsChanged;
                _subscribedRunInfo = null;
            }
        }

        private void HandleCurrentStepsChanged(int previousSteps, int currentSteps)
        {
            if (!IsMovePhaseActive || !AllowUserInput)
                return;

            if (HexClickPlayerController.instance != null && !HexClickPlayerController.instance.isMoving)
            {
                HexClickPlayerController.instance.UpdateMovableParticles(this);
            }
        }

        #region Turn System ---------------
        public void EntityEndTurn()
        {

            var entity = CurrentTurn;

            // Clear all previews because the actions has been done
            entity.ClearNextTurnActionPreviews();
            
            entity.EndTurn();
            if (entity.entityType == EntityType.Player)
            {
                TickTileCountdowns();
                _playerMovementBlockedThisTurn = false;
            }

            Debug.Log("Entity end turn");
            if (CheckForFinish() != "none")
            {
                CaptureFinish();
                return;
            };
            HexClickPlayerController.instance.UpdateMovableParticles(this);

            ClearDeadEnemies();

            // Unified start for the next entity
            StartEntityTurn();
        }

        private void DecrementAndUpdateTurnsLeft()
        {
            turnsLeft -= 1;
            TurnsLeftManager.TurnsLeft = turnsLeft;
            TurnsLeftManager.UpdateTurnsLeftVisuals();
        }
        
        private void StartEntityTurn()
        {
            if (CheckForFinish() != "none") return;

            if (_turnOrder.Count == 0)
            {
                Debug.LogWarning("No turn order entries exist.");
                return;
            }

            int attempts = 0;

            do
            {
                _currentTurnIndex = (_currentTurnIndex + 1) % _turnOrder.Count;
                attempts++;

                if (attempts > _turnOrder.Count)
                {
                    Debug.LogWarning("All entities in turn order are Neutral (or invalid).");
                    return;
                }

                int entIndex = _turnOrder[_currentTurnIndex];

                if (entIndex < 0 || entIndex >= entities.Count)
                    continue;

            } while (entities[_turnOrder[_currentTurnIndex]].entityType == EntityType.Neutral);

            var entity = CurrentTurn;
            _currentTurnEntity = entity;
            turnIndicatorManager.SetCurrentTurn(_turnOrder, entities, _currentTurnIndex);

            // The camera follows whoever is taking their turn, and comes back to the player on theirs.
            cameraFollowEntity = entity;
            RefreshSelectedEntityCircle();

            if (entity.entityType == EntityType.Player)
            {
                ActivateMovePhase();
            }
            else
            {
                ActivateEnemyTurnPhase();
            }

            entity.StartTurn();

            if (entity.entityType == EntityType.Player)
            {
                PrePlanAllEnemiesBeforePlayerMove();
            }

            if (entity is NonPlayerEntity enemy)
            {
                // Allies plan again now, against the board as it is: during the player's turn their target
                // may have been pushed, killed, or blocked. Enemies keep the intent they showed the player.
                if (enemy.entityType == EntityType.Friendly)
                    PlanEnemyNextTurn(enemy, showIntent: true, actingNow: true);

                StartCoroutine(MakeEnemyTurn(enemy));
            }
        }

        // actingNow: the entity is planning at the start of its own turn, so everyone acting before it has
        // already moved and it plans against the board as it is.
        private void PlanEnemyNextTurn(NonPlayerEntity enemy, bool showIntent, bool actingNow = false)
        {
            if (enemy == null)
                return;

            if (enemy.behavior == null || enemy.Health <= 0)
            {
                _enemyPlanningPositions.Remove(enemy);
                return;
            }

            PruneEnemyPlanningPositions();
            enemy.behavior.NextTurn(actingNow
                ? new Dictionary<AbstractEntity, Vector2Int>()
                : PlannedPositionsActingBefore(enemy));
            _enemyPlanningPositions[enemy] = GetPlannedFinalPosition(enemy);

            if (showIntent)
            {
                ShowEnemyIntentPreview(enemy);
            }
            else
            {
                enemy.ClearIntentVisuals();
            }
        }

        private void PrePlanEnemyNextTurn(NonPlayerEntity enemy, bool showIntent)
        {
            if (enemy == null)
                return;

            enemy.ClearIntentVisuals();
            if (enemy.behavior == null || enemy.Health <= 0)
            {
                _enemyPlanningPositions.Remove(enemy);
                return;
            }

            string prePlanOption = enemy.behavior.PrePlan();
            if (showIntent)
                enemy.SetPrePlanOption(prePlanOption);
        }

        // Where the entities that act before this one will have moved to by its turn. The ones acting
        // after it haven't moved yet when it acts, so it plans around where they are now. This keeps an
        // ally (which acts first) from aiming at where an enemy is only going to be.
        private Dictionary<AbstractEntity, Vector2Int> PlannedPositionsActingBefore(AbstractEntity planner)
        {
            Dictionary<AbstractEntity, Vector2Int> positions = new Dictionary<AbstractEntity, Vector2Int>();
            foreach (KeyValuePair<AbstractEntity, Vector2Int> entry in _enemyPlanningPositions)
            {
                if (entry.Key != planner && ActsBefore(entry.Key, planner))
                    positions[entry.Key] = entry.Value;
            }

            return positions;
        }

        private void PruneEnemyPlanningPositions()
        {
            List<AbstractEntity> toRemove = new List<AbstractEntity>();
            foreach (AbstractEntity entity in _enemyPlanningPositions.Keys)
            {
                if (entity == null || entity.Health <= 0 || !entities.Contains(entity))
                    toRemove.Add(entity);
            }

            foreach (AbstractEntity entity in toRemove)
            {
                _enemyPlanningPositions.Remove(entity);
            }
        }

        private Vector2Int GetPlannedFinalPosition(NonPlayerEntity enemy)
        {
            if (enemy == null)
                return Vector2Int.zero;

            Vector2Int finalPosition = enemy.positionRowCol;
            if (enemy.plannedAction == null)
                return finalPosition;

            foreach (AbstractAction action in enemy.plannedAction)
            {
                if (action is MoveAction moveAction)
                {
                    finalPosition = HexGridManager.MoveHex(
                        finalPosition,
                        moveAction.Direction,
                        moveAction.Distance);
                }
            }

            return finalPosition;
        }

        private void ShowEnemyIntentPreview(NonPlayerEntity enemy)
        {
            enemy.HandleNextTurnActions(enemy.plannedAction);
            enemy.SetIntent();
        }

        
        private IEnumerator MakeEnemyTurn(NonPlayerEntity nonPlayerEntity)
        {
            if (nonPlayerEntity.behavior == null)
            {
                EntityEndTurn();
                yield break;
            }
            yield return new WaitForSeconds(0.25f * (1/GameSettings.AnimationSpeed));
            yield return nonPlayerEntity.behavior.MakeTurn();
            yield return new WaitForSeconds(0.25f * (1/GameSettings.AnimationSpeed));
            EntityEndTurn();
            
            
        }

        public void ClearDeadEnemies()
        {
            bool removedAny = false;

            for (int i = entities.Count - 1; i >= 0; i--)
            {
                var entity = entities[i];
                if (entity == null)
                {
                    removedAny = true;
                    entities.RemoveAt(i);
                    continue;
                }

                if (entity.Health > 0) continue;

                removedAny = true;
                RemoveBattleTilesForDeadOwner(entity);
                entity.Die();
                entities.RemoveAt(i);
                ScaleDownAndDestroy(entity.gameObject);
            }

            if (removedAny)
            {
                RebuildTurnOrder();

                if (_turnOrder.Count == 0)
                {
                    _currentTurnIndex = -1;
                    turnIndicatorManager.Rebuild(entities, _turnOrder);
                    return;
                }

                // Keep progression sane: next StartEntityTurn() increments, so keep it within [-1 .. Count-1]
                _currentTurnIndex = Mathf.Clamp(_currentTurnIndex, -1, _turnOrder.Count - 1);

                turnIndicatorManager.Rebuild(entities, _turnOrder);
                turnIndicatorManager.SetCurrentTurn(_turnOrder, entities, _currentTurnIndex);
            }
            else
            {
                // still rebuild UI if you want, but not necessary for turn logic
                // turnIndicatorManager.Rebuild(_entities);
            }
        }

        private void ScaleDownAndDestroy(GameObject entityObject)
        {
            if (entityObject == null)
                return;

            LerpPosition lerpPosition = entityObject.GetComponent<LerpPosition>();
            if (lerpPosition != null)
            {
                lerpPosition.targetScale = Vector3.zero;
            }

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

        public void PlayerEndTurn()
        {
            if (!Manager.IsCurrent<PlayingState>())
                return;

            if (CurrentTurn.entityType != EntityType.Player)
                return;

            if (!AllowUserInput)
                return;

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
            DecrementAndUpdateTurnsLeft();
            
        }

        public void PlayerEndPhase()
        {
            PlayerEndTurn();
        }

        public void CaptureFinish()
        {
            if (!Manager.IsCurrent<PlayingState>())
                return;

            string finish = CheckForFinish();
            if (finish == "enemy")
            {
                if (_finishCoroutine != null)
                {
                    StopCoroutine(_finishCoroutine);
                    _finishCoroutine = null;
                }

                EntityWon();
                return;
            }

            if (_finishCoroutine != null)
                return;

            if (finish == "player")
            {
                _finishCoroutine = StartCoroutine(PlayerWonAfterDeaths());
            }
        }

        private IEnumerator PlayerWonAfterDeaths()
        {
            AllowUserInput = false;

            float waitSeconds = GetLongestPendingDeathAnimation();
            if (waitSeconds > 0f)
                yield return new WaitForSeconds(waitSeconds);

            _finishCoroutine = null;

            string finish = CheckForFinish();
            if (finish == "enemy")
                EntityWon();
            else if (finish == "player")
                PlayerWon();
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

                Spine.Animation deathAnimation =
                    entity.skeletonAnimation.Skeleton?.Data?.FindAnimation("die");

                if (deathAnimation != null)
                    longestDuration = Mathf.Max(longestDuration, deathAnimation.Duration);
            }

            return longestDuration;
        }

        private void UpdateNextTurnAttacks()
        {
            foreach (Vector2Int pos in HexGridManager.Instance.GetAllGridPositions())
            {
                GOList list = HexGridManager.Instance.GetWorldHexObject(pos).GetComponent<GOList>();
                list.GetValue("Particles").SetActive(false);
                list.GetValue("Damage").SetActive(false);
            }

        }

        public void PlayerWon()
        {
            if (!Manager.IsCurrent<PlayingState>())
                return;

            var results = new List<EncounterResult>
            {
                new() { type = EncounterResultType.Money, amount = RewardMoney + turnsLeft }
            };
            if (encounterData?.rewards != null)
                results.AddRange(encounterData.rewards);

            ShowEncounterResults(results, false);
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

        public void EntityWon()
        {
            if (!Manager.IsCurrent<PlayingState>())
                return;

            if (player != null && player.Health > 0 && turnsLeft == 0)
            {
                ShowEncounterResults(new List<EncounterResult>
                {
                    new() { type = EncounterResultType.Money, amount = -timeoutGoldPenalty },
                    new() { type = EncounterResultType.Health, amount = -timeoutHealthPenalty }
                }, true);
                return;
            }

            if (GameStateManager.Instance.GetState<GameOverState>() != null)
            {
                GameStateManager.Instance.Change<GameOverState>();
            }
            else
            {
                Debug.LogWarning("GameOverState is not registered on the GameStateManager.");
            }
        }

        public string CheckForFinish()
        {
            // Player death always wins ties and must not depend on whether dead
            // entities have already been pruned from the combat entity list.
            if (player == null || player.Health <= 0 || turnsLeft == 0)
                return "enemy";

            foreach (AbstractEntity entity in entities)
            {
                if (entity != null &&
                    entity.entityType == EntityType.Enemy &&
                    entity.Health > 0)
                {
                    return "none";
                }
            }

            return "player";
        }
        #endregion

        #region Entity Manager ---------------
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

        public List<AbstractEntity> GetEntities()
        {
            return entities;
        }

        public bool IsPlayerAttackTarget(AbstractEntity entity)
        {
            return entity != null &&
                   entity.Health > 0 &&
                   (entity.entityType == EntityType.Enemy || entity.entityType == EntityType.Neutral);
        }

        public bool IsValidHex(Vector2Int coords)
        {
            if (_grid.HexType(coords) == "none") return false;
            return !EntitiesOnHex(coords, out _);
        }

        public bool MoveEntity(AbstractEntity ent, string dir, int dist)
        {
            if (ent == null || ent.Health <= 0)
                return false;

            var target = HexGridManager.MoveHex(ent.positionRowCol, dir, dist);
            if (!IsValidHex(target)) return false;
            if (IsMovementBlocked(ent, Mathf.Max(1, dist))) return false;

            ent.MoveEntity(target);
            QueueEnemyIntentRefreshAfterMove(ent);

            if (ent.entityType == EntityType.Player)
            {
                PlayerMovesThisTurn += Mathf.Max(1, dist);
                TriggerPlayerTileLand(target, ent);
                BattleStats.TilesMovedThisBattle += dist;
                BattleStats.TilesMovedThisTurn += dist;
                Deck.Instance?.MarkPlayabilityDirty();
            }

            return true;
        }

        private bool IsMovementBlocked(AbstractEntity ent, int distance)
        {
            if (ent == null)
                return true;

            if (ent.entityType == EntityType.Player && IsPlayerMovementBlocked)
                return true;

            return ent.StatusesBlockMovement(Mathf.Max(1, distance));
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
            if (firstPosition == secondPosition)
                return false;

            if (!IsBoardHex(firstPosition) || !IsBoardHex(secondPosition))
                return false;

            if (HasOtherLiveEntityOnHex(firstPosition, first, second) ||
                HasOtherLiveEntityOnHex(secondPosition, first, second))
            {
                return false;
            }

            if (IsMovementBlocked(first, 1) || IsMovementBlocked(second, 1))
                return false;

            first.MoveEntity(secondPosition);
            second.MoveEntity(firstPosition);

            QueueEnemyIntentRefreshAfterMove(first);
            QueueEnemyIntentRefreshAfterMove(second);

            RecordPlayerSwapMove(first, secondPosition);
            RecordPlayerSwapMove(second, firstPosition);
            Deck.Instance?.MarkPlayabilityDirty();

            return true;
        }

        private bool IsBoardHex(Vector2Int coords)
        {
            return _grid != null && _grid.HexType(coords) != "none";
        }

        private bool HasOtherLiveEntityOnHex(Vector2Int coords, AbstractEntity first, AbstractEntity second)
        {
            if (!EntitiesOnHex(coords, out List<AbstractEntity> entitiesOnHex))
                return false;

            foreach (AbstractEntity entity in entitiesOnHex)
            {
                if (entity != null &&
                    entity.Health > 0 &&
                    entity != first &&
                    entity != second)
                {
                    return true;
                }
            }

            return false;
        }

        private void RecordPlayerSwapMove(AbstractEntity entity, Vector2Int target)
        {
            if (entity == null || entity.entityType != EntityType.Player)
                return;

            PlayerMovesThisTurn += 1;
            TriggerPlayerTileLand(target, entity);
            BattleStats.TilesMovedThisBattle += 1;
            BattleStats.TilesMovedThisTurn += 1;
        }
        
        public bool MoveEntity(AbstractEntity ent, Vector2Int target)
        {
            if (ent == null || ent.Health <= 0)
                return false;

            if (!IsValidHex(target)) 
                return false;

            // TODO: DEBUG
            int dist = 1;
            if (IsMovementBlocked(ent, dist)) return false;
            
            ent.MoveEntity(target);
            QueueEnemyIntentRefreshAfterMove(ent);

            if (ent.entityType == EntityType.Player)
            {
                PlayerMovesThisTurn += Mathf.Max(1, dist);
                TriggerPlayerTileLand(target, ent);

                BattleStats.TilesMovedThisBattle += dist;
                BattleStats.TilesMovedThisTurn += dist;
                Deck.Instance?.MarkPlayabilityDirty();
            }

            return true;
        }

        // The attacker is whoever made the attack, when it's known. The player and allies never hurt each
        // other, so a player's area attack passes over allies and an ally's attack passes over the player.
        public CardEventResult DamageEntities(
            Vector2Int coords,
            int dmg,
            AbstractStatus status,
            AbstractCardEvent sourceEvent = null,
            AbstractEntity attacker = null)
        {
            CardEventResult result = new CardEventResult(sourceEvent);

            foreach (var e in entities)
            {
                if (e.positionRowCol == coords)
                {
                    if (IsFriendlyFire(attacker, e))
                        continue;

                    float healthBeforeDamage = e.Health;
                    e.Damage(dmg);

                    if (healthBeforeDamage > 0)
                    {
                        result.DamagedEntities.Add(e);
                    }

                    if (healthBeforeDamage > 0 && e.Health <= 0)
                    {
                        result.DefeatedEntities.Add(e);
                    }

                    e.ApplyStatus(status);
                    StatusApplicationFx.TryPlay(status, e);
                }
            }

            foreach (AbstractEntity defeatedEntity in result.DefeatedEntities)
            {
                RemoveBattleTilesForDeadOwner(defeatedEntity);
            }

            return result;
        }

        // Enemies keep hitting each other as before; only the player's side is spared from itself.
        private static bool IsFriendlyFire(AbstractEntity attacker, AbstractEntity target)
        {
            return attacker != null &&
                   target != null &&
                   attacker != target &&
                   EntitySides.IsPlayerSide(attacker.entityType) &&
                   EntitySides.IsPlayerSide(target.entityType);
        }
        #endregion

        public override PlayingStateSaveData CaptureSaveData()
        {
            return new PlayingStateSaveData
            {
                encounterData = encounterData,
                rewardMoney = RewardMoney,
                mapProgressLayer = MapProgressLayer,
                mapProgressLayerCount = MapProgressLayerCount,
                tileCountdownStates = CaptureTileCountdownStates(),
                battleTiles = CaptureBattleTiles()
            };
        }
        
    }
}
