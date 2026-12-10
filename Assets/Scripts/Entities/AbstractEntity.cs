using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cards.Actions;
using Cards.CardEvents;
using Entities.Enemies;
using Grid;
using Spine.Unity;
using StateManager;
using TMPro;
using Types.Statuses;
using Types.Tiles;
using UnityEngine.AdaptivePerformance.Provider;
using UnityEngine.UI;
using Util;

namespace Entities
{
    using UnityEngine;

    public abstract class AbstractEntity : MonoBehaviour
    {
        public EyesFollowMouse eyesFollowMouse;
        public float initialHealth;
        public List<AbstractAction> plannedAction = new List<AbstractAction>();
        public AbstractEntityBehavior behavior;
        public GOList GoList;
        public SkeletonAnimation skeletonAnimation;
        private Coroutine _blinkCoroutine;
        private bool _isDead;
        
        public List<AbstractAction> nextTurnActions = new List<AbstractAction>();

        public float _health;
        public EntityType entityType = EntityType.Enemy;
        private const float PlayerDamageShakeMagnitude = 0.08f;
        private const float EnemyDamageShakeMagnitude = 0.035f;
        private const float PlayerDamageShakeDamping = 8f;
        private const float EnemyDamageShakeDamping = 10f;
        private const string MoveFxKey = "ToonPunchLight";
        private const float MoveFxScale = 0.7f;
        // The move effect's own playback speed, used in place of the FXManager's so changing that leaves
        // it alone. It still scales with the animation speed setting.
        private const float MoveFxPlaybackSpeed = 0.8f;
        // How far behind the entity the move effect starts, in hexes.
        private const float MoveFxBackOffsetHexes = 0.25f;
        private Camera _previewHoverCamera;

        public Image turnIndicatorIcon;
        
        // Generic random to generate specific entity randoms predictably 
        public static RandomState guidRandom = RunInfo.NewRandom("eguid");
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ResetStaticsOnLoad()
        {
            ResetStatics();
        }

        public static void ResetStatics()
        {
            guidRandom = RunInfo.NewRandom("eguid");
        }
        
        public static string GenerateDeterministicId()
        {
            byte[] bytes = new byte[16];
            guidRandom.NextBytes(bytes);
            return new Guid(bytes).ToString();
        }
        
        
        // Unique entity random
        public RandomState EntityRandom = RunInfo.NewRandom(GenerateDeterministicId());
        
        public Dictionary<Vector2Int, int> CalculateDistanceMap(Vector2Int hexPosition, PlayingState playingState, AbstractEntity nonblock = null)
        {
            List<Vector2Int> blockers = new List<Vector2Int>();
            
            foreach (AbstractEntity abstractEntity in playingState.GetEntities())
            {
                if (abstractEntity == this)
                    continue;

                if (nonblock != null && abstractEntity == nonblock)
                    continue;
                
                blockers.Add(abstractEntity.positionRowCol);
            }
            
            Dictionary<Vector2Int, int> distanceMap = HexGridManager.Instance.CalculateDistanceMap(hexPosition, blockers);
            
            return distanceMap;
        }
        
        public float Health
        {
            get => _health;
            set
            {
                if (entityType == EntityType.Player)
                {
                    BattleStats.HealDoneThisBattle += Math.Max((int) (value-_health), 0);
                    BattleStats.HealDoneThisTurn += Math.Max((int) (value-_health), 0);
                }
                _health = Math.Min(value, initialHealth);
            }
        }
        private float _shield;

        public float Shield
        {
            get => _shield;
            set
            {
                if (entityType == EntityType.Player)
                {
                    BattleStats.ShieldDoneThisBattle += Math.Max((int) (value-_shield), 0);
                    BattleStats.ShieldDoneThisTurn += Math.Max((int) (value-_shield), 0);
                }
                _shield = value;
                
            }
        }
        
        public Vector2Int positionRowCol;

        public ParticleSystem hurtSystem;
        private float? _hurtSystemBaseSpeed;

        // The hurt particles play at the same speed as the FXManager's effects.
        private void PlayHurtParticles()
        {
            if (hurtSystem == null)
                return;

            ParticleSystem.MainModule main = hurtSystem.main;
            _hurtSystemBaseSpeed ??= main.simulationSpeed;
            main.simulationSpeed = _hurtSystemBaseSpeed.Value * FXManager.EffectSpeed;
            hurtSystem.Play();
        }
        public StatusManager statusManager;
        public HealthBarManager healthBarManager;
        [SerializeField] private Vector3 boardWorldEulerAngles = new Vector3(-70f, 0f, 0f);
        private Vector3 boardLocalOffset = new Vector3(0f, 0f, -0.252f);

        public void MoveEntity(Vector2Int newCoords)
        {
            Vector2Int previousCoords = positionRowCol;
            PlayMoveFx(previousCoords, newCoords);

            positionRowCol = newCoords;
            GameObject currentHex = HexGridManager.Instance.GetWorldHexObject(positionRowCol);
            transform.SetParent(currentHex.transform.GetChild(3));

            Quaternion boardRotation = Quaternion.Euler(boardWorldEulerAngles);
            transform.rotation = boardRotation;

            LerpPosition lerpPosition = GetComponent<LerpPosition>();
            lerpPosition.targetLocation = boardLocalOffset;
            lerpPosition.targetRotation = lerpPosition.isLocal ? transform.localRotation : boardRotation;
            
        }

        private void PlayMoveFx(Vector2Int sourceCoords, Vector2Int targetCoords)
        {
            if (sourceCoords == targetCoords || FXManager.Instance == null)
                return;

            if (!TryGetHexWorldPosition(sourceCoords, out Vector3 sourcePosition) ||
                !TryGetHexWorldPosition(targetCoords, out Vector3 targetPosition))
            {
                return;
            }

            Vector3 moveDirection = targetPosition - sourcePosition;
            if (moveDirection.sqrMagnitude <= Mathf.Epsilon)
                return;

            // Starts on the entity and is attached to it, so it travels with the entity to its new tile.
            if (!FXManager.Instance.TryPlayAttached(MoveFxKey, transform, transform.position, out GameObject moveFx) ||
                moveFx == null)
            {
                return;
            }

            // Lined up with the move as it looks on screen, bursting back the way the entity came from. The
            // board tilts away from the camera, so the move itself points partly into the screen, and up or
            // down moves would show the effect end-on. Its up faces the camera, the way the effect was made.
            Camera mainCamera = Camera.main;
            Vector3 towardCamera = mainCamera != null ? -mainCamera.transform.forward : Vector3.back;
            Vector3 screenDirection = Vector3.ProjectOnPlane(moveDirection, towardCamera);
            if (screenDirection.sqrMagnitude <= Mathf.Epsilon)
                return;

            moveFx.transform.rotation = Quaternion.LookRotation(-screenDirection.normalized, towardCamera);

            // A bit smaller, down on the hex's face instead of the entity's raised standing point, and set back
            // a little behind the entity on screen.
            Vector3 downToHex = transform.parent != null
                ? transform.parent.TransformVector(-boardLocalOffset)
                : -boardLocalOffset;
            moveFx.transform.localScale *= MoveFxScale;
            // The FXManager already played it at EffectSpeed; swap that for the move effect's own speed.
            float appliedSpeed = FXManager.EffectSpeed;
            float speedChange = appliedSpeed > Mathf.Epsilon
                ? MoveFxPlaybackSpeed * GameSettings.AnimationSpeed / appliedSpeed
                : 1f;
            foreach (ParticleSystem particles in moveFx.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = particles.main;
                main.simulationSpeed *= speedChange;
            }

            moveFx.transform.position = transform.position + downToHex -
                                        screenDirection.normalized * (MoveFxBackOffsetHexes * GetHexWorldSpacing());

            // Moving down the screen, the effect is behind the entity, so it draws under it.
            Vector3 screenUp = mainCamera != null ? mainCamera.transform.up : Vector3.up;
            if (Vector3.Dot(screenDirection, screenUp) < 0f && TryGetBodySortingOrder(out int bodyOrder))
            {
                foreach (Renderer fxRenderer in moveFx.GetComponentsInChildren<Renderer>(true))
                    fxRenderer.sortingOrder = bodyOrder - 1;
            }
        }

        // The world distance between neighboring hexes.
        private static float GetHexWorldSpacing()
        {
            if (HexGridManager.Instance == null)
                return 1f;

            return Vector3.Distance(
                HexGridManager.Instance.GetHexWorldPosition(Vector2Int.zero),
                HexGridManager.Instance.GetHexWorldPosition(
                    HexGridManager.MoveHex(Vector2Int.zero, HexGridManager.HexDirections[0], 1)));
        }

        // The draw order of this entity's body: its Spine character, or an enemy's sprite when it has none.
        private bool TryGetBodySortingOrder(out int order)
        {
            order = 0;

            if (skeletonAnimation != null && skeletonAnimation.isActiveAndEnabled &&
                skeletonAnimation.TryGetComponent(out MeshRenderer characterRenderer))
            {
                order = characterRenderer.sortingOrder;
                return true;
            }

            EnemyRig rig = GetComponent<EnemyRig>();
            if (rig != null && rig.Sprite != null && rig.Sprite.enabled)
            {
                order = rig.Sprite.sortingOrder;
                return true;
            }

            return false;
        }

        private bool TryGetHexWorldPosition(Vector2Int coords, out Vector3 position)
        {
            position = Vector3.zero;

            if (HexGridManager.Instance == null ||
                !HexGridManager.Instance._hexObjects.TryGetValue(coords, out GameObject hexObject) ||
                hexObject == null)
            {
                return false;
            }

            position = hexObject.transform.position;
            return true;
        }

        public void Start()
        {
            if (skeletonAnimation != null)
            {

                _blinkCoroutine = StartCoroutine(Blink());

            }
        }
        public IEnumerator Blink()
        {
            while (!_isDead)
            {
                yield return new WaitForSeconds(Random.Range(1.5f, 4.5f));

                if (_isDead || skeletonAnimation == null)
                    yield break;

                if (TrySetAnimation(1, "blink", false))
                {
                    skeletonAnimation.AnimationState.AddEmptyAnimation(1, 0.1f, 0f);
                }
            }
        }

        public void Update()
        {
            if (healthBarManager != null)
                healthBarManager.SetValues(Health, initialHealth, Shield);

            _planHovered = HidesPlanUntilHovered && IsMouseHoveringThisEntity();

            UpdateEnemyPreviewArrowVisibility();

            UpdateEntityHoverState();

            FollowEyes();
        }

        // Allies keep their plans to themselves: their intent bubble, arrows and tile warnings only show
        // while the mouse is over them, never from the tiles they're aiming at.
        public bool HidesPlanUntilHovered => entityType == EntityType.Friendly;
        public bool IsPlanPreviewVisible => !HidesPlanUntilHovered || _planHovered;
        private bool _planHovered;

        protected virtual void UpdateEntityHoverState()
        {
        }

        private void UpdateEnemyPreviewArrowVisibility()
        {
            if ((entityType != EntityType.Enemy && entityType != EntityType.Friendly) ||
                arrowUUIDs.Count == 0 ||
                SpriteArrowManager.Instance == null)
            {
                return;
            }

            bool isEntityHovered = HidesPlanUntilHovered ? _planHovered : IsMouseHoveringThisEntity();
            foreach (string arrowUUID in arrowUUIDs)
            {
                bool isArrowHovered = isEntityHovered ||
                                      (!HidesPlanUntilHovered &&
                                       _arrowTargetPositions.TryGetValue(arrowUUID, out Vector2Int targetPosition) &&
                                       IsMouseHoveringHex(targetPosition));

                SpriteArrowManager.Instance.SetEnemyPreviewArrowVisible(arrowUUID, isArrowHovered);
            }
        }

        protected bool IsMouseHoveringThisEntity()
        {
            if (_previewHoverCamera == null)
                _previewHoverCamera = Camera.main;

            if (_previewHoverCamera == null)
                return false;

            Ray ray = _previewHoverCamera.ScreenPointToRay(Input.mousePosition);

            if (Physics.Raycast(ray, out RaycastHit hit3D, Mathf.Infinity) &&
                hit3D.collider != null &&
                hit3D.collider.GetComponentInParent<AbstractEntity>() == this)
            {
                return true;
            }

            RaycastHit2D hit2D = Physics2D.GetRayIntersection(ray, Mathf.Infinity);
            return hit2D.collider != null &&
                   hit2D.collider.GetComponentInParent<AbstractEntity>() == this;
        }

        private bool IsMouseHoveringHex(Vector2Int hexPosition)
        {
            if (_previewHoverCamera == null)
                _previewHoverCamera = Camera.main;

            if (_previewHoverCamera == null ||
                HexGridManager.Instance == null ||
                !HexGridManager.Instance._hexObjects.TryGetValue(hexPosition, out GameObject hexObject) ||
                hexObject == null)
            {
                return false;
            }

            Ray ray = _previewHoverCamera.ScreenPointToRay(Input.mousePosition);

            if (Physics.Raycast(ray, out RaycastHit hit3D, Mathf.Infinity) &&
                hit3D.collider != null &&
                (hit3D.collider.transform == hexObject.transform ||
                 hit3D.collider.transform.IsChildOf(hexObject.transform)))
            {
                return true;
            }

            RaycastHit2D hit2D = Physics2D.GetRayIntersection(ray, Mathf.Infinity);
            return hit2D.collider != null &&
                   (hit2D.collider.transform == hexObject.transform ||
                    hit2D.collider.transform.IsChildOf(hexObject.transform));
        }


        public void FollowEyes()
        {
            if (eyesFollowMouse == null)
            {
                return;
            }
            bool attacking = false;
            if (plannedAction.Count > 0)
            {
                
                foreach (AbstractAction action in plannedAction)
                {
                    if (action is DirectionalAttackAction attackAction)
                    {
                        Vector2Int targetHexPos = HexGridManager.MoveHex(positionRowCol, attackAction.Direction,
                            attackAction.Distance);
                        eyesFollowMouse.setTargetPosition = HexGridManager.GetHexCenter(targetHexPos.x, targetHexPos.y);
                        attacking = true;
                    }
                }
            }
            if (!attacking)
            {
                PlayingState playingState = GameStateManager.Instance.GetCurrent<PlayingState>();
                Vector2Int playerPos = playingState.player.positionRowCol;
                eyesFollowMouse.setTargetPosition = HexGridManager.GetHexCenter(playerPos.x, playerPos.y);
            }        
        }
        
        public virtual void StartTurn()
        {
            HandleStartTurnShield();
            TriggerStartTurnStatuses();
            
            
            // Play all queued actions for next turn
            foreach (AbstractAction action in nextTurnActions)
            {

                Debug.Log("Queued action for next turn " + action.GetText());
                CardEventContext context = new CardEventContext();
                foreach (AbstractCardEvent modifiedEvent in ModifyEvents(action.Activate(Cards.CardPlayContext.ForEntity(this, previewMode: false))))
                {
                    CardEventResult result = modifiedEvent.ActivateWithResult(this, context);
                    context.Record(result);
                }

                CardEventPipeline.NotifyCardResolved(context);
            }
            nextTurnActions.Clear();
        }

        private void HandleStartTurnShield()
        {
            if (!TryPreserveShieldOnStartTurn())
                _shield = 0;
        }

        private bool TryPreserveShieldOnStartTurn()
        {
            if (statusManager == null)
                return false;

            foreach (AbstractStatus status in statusManager.statusList.ToList())
            {
                if (status.Amount <= 0 || !status.PreservesShieldOnStartTurn(this))
                    continue;

                status.OnShieldPreservedStartTurn();
                return true;
            }

            return false;
        }
        
        public List<AbstractCardEvent> ModifyEvents(List<AbstractCardEvent> events, bool previewMode = false)
        {
            return CardEventPipeline.Apply(events, this, previewMode: previewMode);
        }
        public virtual void EndTurn()
        {
            Debug.Log("End Turn: " + this.name);
            if (statusManager)
            {
                foreach (AbstractStatus abstractStatus in statusManager.statusList.ToList())
                {
                    abstractStatus.OnEndTurn();
                }
            }
            
        }

        public virtual void ApplyStatus(AbstractStatus abstractStatus)
        {
            if (abstractStatus == null)
            {
                return;
            }
            
            Debug.Log("Type of status applied " + abstractStatus.GetType());

            if (statusManager == null)
            {
                return;
            }

            // Poison's effect plays from StatusApplicationFx, which every caller runs right after this.
            if (abstractStatus is DizzyStatus)
            {
                FXManager.Instance.TryPlay("StunExplosion", transform.position);
            }

            int amountAdded = abstractStatus.Amount;
            AbstractStatus existing = statusManager.statusList.FirstOrDefault(s => s.GetType() == abstractStatus.GetType());
            if (existing != null)
            {
                existing.Amount += abstractStatus.Amount;
                existing.OnApply(this, amountAdded);
            }
            else
            {
                abstractStatus.Entity = this;
                statusManager.statusList.Add(abstractStatus);
                abstractStatus.OnApply(this, amountAdded);
            }

            Deck.Instance?.MarkPlayabilityDirty();
        }
        
        public virtual void Damage(int damage, bool triggerDamageReceivedStatuses = true)
        {
            if (_isDead)
                return;

            Debug.Log("Damaged for " + damage);


            PlayHurtParticles();

            float healthBeforeDamage = Health;
            
            if (Shield > 0)
            {
                Shield -= damage;
                if (Shield < 0)
                {
                    float overflowDamage = -Shield;
                    Shield = 0;
                    Health -= overflowDamage;
                }
            }
            else
            {
                Health -= damage;
            }

            Health = Mathf.Clamp(Health, 0, initialHealth);
            int healthDamageReceived = Mathf.Max(0, Mathf.RoundToInt(healthBeforeDamage - Health));
            if (triggerDamageReceivedStatuses && healthDamageReceived > 0)
            {
                TriggerDamageReceivedStatuses(healthDamageReceived);
            }

            ShakeOnDamage();

            // Instantiate damage number
            GameObject newDamageNumber = Instantiate(GoList.GetValue("DamageValueParticle"), transform);
            newDamageNumber.GetComponent<TextMeshPro>().text = "" + damage;

            if (_health <= 0)
            {
                Die();
                return;
            }

            PlayHurtAnimation();
            
        }

        public bool StatusesBlockMovement(int distance)
        {
            if (statusManager == null)
                return false;

            foreach (AbstractStatus status in statusManager.statusList.ToList())
            {
                if (status.BlocksMovement(this, distance))
                {
                    Deck.Instance?.MarkPlayabilityDirty();
                    return true;
                }
            }

            return false;
        }

        protected void TriggerTurnResourcesReadyStatuses()
        {
            if (statusManager == null)
                return;

            foreach (AbstractStatus status in statusManager.statusList.ToList())
            {
                status.OnTurnResourcesReady();
            }
        }

        private void TriggerStartTurnStatuses()
        {
            if (statusManager == null)
                return;

            foreach (AbstractStatus status in statusManager.statusList.ToList())
            {
                status.OnStartTurn();
            }
        }

        private void TriggerDamageReceivedStatuses(int damage)
        {
            if (statusManager == null)
                return;

            foreach (AbstractStatus status in statusManager.statusList.ToList())
            {
                status.OnDamageReceived(damage);
            }
        }

        private void TriggerDeathStatuses()
        {
            if (statusManager == null)
                return;

            foreach (AbstractStatus status in statusManager.statusList.ToList())
            {
                status.OnDeath();
            }
        }

        private void PlayHurtAnimation()
        {
            if (skeletonAnimation == null)
                return;

            if (TrySetAnimation(0, "hurt", false))
            {
                TryAddAnimation(0, "idle", true, 0f);
            }
        }

        private void ShakeOnDamage()
        {
            if (ScreenShake.Instance == null)
                return;

            if (entityType == EntityType.Player)
            {
                ScreenShake.Instance.Shake(PlayerDamageShakeMagnitude, PlayerDamageShakeDamping);
                return;
            }

            ScreenShake.Instance.Shake(EnemyDamageShakeMagnitude, EnemyDamageShakeDamping);
        }

        
        List<string> arrowUUIDs = new List<string>();
        private readonly Dictionary<string, Vector2Int> _arrowTargetPositions = new Dictionary<string, Vector2Int>();
        private readonly Dictionary<int, List<string>> _arrowUUIDsByActionIndex = new Dictionary<int, List<string>>();

        public virtual void ClearNextTurnActionPreviews()
        {
            foreach (string arrowUUID in arrowUUIDs)
            {
                SpriteArrowManager.Instance.DestroyArrow(arrowUUID);
            }

            arrowUUIDs.Clear();
            _arrowTargetPositions.Clear();
            _arrowUUIDsByActionIndex.Clear();

            foreach (Vector2Int pos in HexGridManager.Instance._hexObjects.Keys)
            {
                HexGridManager.Instance.GetWorldHexObject(pos).GetComponent<HexPreviewHandler>().RemoveEventsForEntity(this);
            }
        }

        public virtual void ClearNextTurnActionPreviewForAction(AbstractAction action)
        {
            if (action == null || plannedAction == null)
                return;

            int actionIndex = plannedAction.IndexOf(action);
            if (actionIndex < 0)
                return;

            ClearNextTurnActionPreviewForActionIndex(actionIndex);
        }

        private void ClearNextTurnActionPreviewForActionIndex(int actionIndex)
        {
            if (_arrowUUIDsByActionIndex.TryGetValue(actionIndex, out List<string> actionArrowUUIDs))
            {
                foreach (string arrowUUID in actionArrowUUIDs)
                {
                    SpriteArrowManager.Instance.DestroyArrow(arrowUUID);
                    arrowUUIDs.Remove(arrowUUID);
                    _arrowTargetPositions.Remove(arrowUUID);
                }

                _arrowUUIDsByActionIndex.Remove(actionIndex);
            }

            foreach (Vector2Int pos in HexGridManager.Instance._hexObjects.Keys)
            {
                HexGridManager.Instance.GetWorldHexObject(pos)
                    .GetComponent<HexPreviewHandler>()
                    .RemoveEventsForEntityAction(this, actionIndex);
            }
        }

        public virtual void HandleNextTurnActions(List<AbstractAction> actions)
        {
            ClearNextTurnActionPreviews();

            List<AbstractStatus> plannedSelfStatuses = new List<AbstractStatus>();

            for (int actionIndex = 0; actionIndex < actions.Count; actionIndex++)
            {
                AbstractAction action = actions[actionIndex];
                Vector2Int actionSourcePosition = positionRowCol;
                if (behavior != null &&
                    behavior.TryGetPlannedActionSource(action, out Vector2Int plannedSourcePosition))
                {
                    actionSourcePosition = plannedSourcePosition;
                }

                List<AbstractCardEvent> modifiedEvents = ModifyEvents(
                    action.Activate(Cards.CardPlayContext.ForEntity(this, previewMode: true)),
                    previewMode: true
                );

                foreach (AbstractStatus plannedSelfStatus in plannedSelfStatuses)
                {
                    modifiedEvents = plannedSelfStatus.Modify(modifiedEvents, previewMode: true);
                }

                foreach (AbstractCardEvent abstractCardEvent in modifiedEvents)
                {
                    if (abstractCardEvent.PreviewSourceActionIndex < 0)
                        abstractCardEvent.PreviewSourceActionIndex = actionIndex;

                    if (abstractCardEvent is ApplyStatusToEntityCardEvent applyStatusEvent &&
                        applyStatusEvent.target == this &&
                        applyStatusEvent.status != null)
                    {
                        plannedSelfStatuses.Add(applyStatusEvent.status);
                    }

                    Vector2Int pos = new Vector2Int(-20000, -20000);

                    if (abstractCardEvent is AttackCardEvent attackCardEvent)
                    {
                        if (attackCardEvent.usePosition)
                        {
                            pos = attackCardEvent.position;
                        }
                        else
                        {
                            pos = HexGridManager.MoveHex(
                                actionSourcePosition,
                                attackCardEvent.direction,
                                attackCardEvent.distance
                            );
                        }
                    }
                    else if (abstractCardEvent is MoveCardEvent moveCardEvent)
                    {
                        pos = HexGridManager.MoveHex(
                            actionSourcePosition,
                            moveCardEvent.direction,
                            moveCardEvent.distance
                        );
                    }

                    if (!pos.Equals(new Vector2Int(-20000, -20000)) &&
                        HexGridManager.Instance.GetAllGridPositions().Contains(pos))
                    {
                        GameObject hex = HexGridManager.Instance.GetWorldHexObject(pos);
                        HexPreviewHandler hexHandler = hex.GetComponent<HexPreviewHandler>();

                        hexHandler.AddPreviewEvent(this, abstractCardEvent);

                        // Always show arrow
                        if (abstractCardEvent is AttackCardEvent attack)
                        {
                            AddEnemyPreviewArrow(
                                actionIndex,
                                actionSourcePosition,
                                pos,
                                SpriteArrowManager.ArrowKind.Attack,
                                "AttackIcon",
                                attack.amount);
                        }
                        else if (abstractCardEvent is MoveCardEvent)
                        {
                            AddEnemyPreviewArrow(
                                actionIndex,
                                actionSourcePosition,
                                pos,
                                SpriteArrowManager.ArrowKind.Move,
                                "",
                                0);
                        }
                    }
                }
            }
        }

        private void AddEnemyPreviewArrow(
            int actionIndex,
            Vector2Int tail,
            Vector2Int head,
            SpriteArrowManager.ArrowKind kind,
            string icon,
            int amount)
        {
            if (SpriteArrowManager.Instance == null)
                return;

            // Move arrows run along the hex floor; attack arrows come out of the body.
            string arrowUUID = SpriteArrowManager.Instance.CreateArrow(
                kind == SpriteArrowManager.ArrowKind.Move ? SpriteArrowManager.TileCenter(tail) : ArrowOrigin(tail),
                SpriteArrowManager.TileCenter(head),
                kind,
                icon,
                amount,
                enemyPreview: true);

            arrowUUIDs.Add(arrowUUID);
            _arrowTargetPositions[arrowUUID] = head;
            if (!_arrowUUIDsByActionIndex.TryGetValue(actionIndex, out List<string> actionArrowUUIDs))
            {
                actionArrowUUIDs = new List<string>();
                _arrowUUIDsByActionIndex[actionIndex] = actionArrowUUIDs;
            }

            actionArrowUUIDs.Add(arrowUUID);
        }

        // Where this entity's attack arrows start: the middle of its body, followed every frame. For a plan that
        // starts from another hex (after a planned move), the same point carried over to that hex.
        public Func<Vector3> ArrowOrigin(Vector2Int sourceHex)
        {
            Vector3 localBodyCentre = transform.InverseTransformPoint(GetBodyCentre());

            Vector3 Evaluate() =>
                transform.TransformPoint(localBodyCentre) +
                SpriteArrowManager.GetTileCenter(sourceHex) -
                SpriteArrowManager.GetTileCenter(positionRowCol);

            Vector3 last = Evaluate();
            return () =>
            {
                if (this != null) // Keep the last point once the entity is destroyed.
                    last = Evaluate();
                return last;
            };
        }

        // The centre of the visible body: its Spine character, or an enemy's sprite when it has none.
        private Vector3 GetBodyCentre()
        {
            Renderer body = null;
            if (skeletonAnimation != null && skeletonAnimation.isActiveAndEnabled &&
                skeletonAnimation.TryGetComponent(out MeshRenderer characterRenderer))
            {
                body = characterRenderer;
            }
            else
            {
                EnemyRig rig = GetComponent<EnemyRig>();
                if (rig != null && rig.Sprite != null && rig.Sprite.enabled)
                    body = rig.Sprite;
            }

            return body != null && body.bounds.size.sqrMagnitude > 0f ? body.bounds.center : transform.position;
        }


        public virtual void Die()
        {
            if (_isDead)
                return;

            _isDead = true;
            TriggerDeathStatuses();

            // Rip entity :(
            Debug.Log("I have died");

            if (_blinkCoroutine != null)
            {
                StopCoroutine(_blinkCoroutine);
                _blinkCoroutine = null;
            }

            if (skeletonAnimation != null)
            {
                skeletonAnimation.AnimationState.ClearTrack(1);

                if (HasSkeletonAnimation("die"))
                {
                    skeletonAnimation.AnimationState.ClearTrack(0);
                    TrySetAnimation(0, "die", false);
                }
            }

            plannedAction = new List<AbstractAction>();
            HandleNextTurnActions(plannedAction);
            // Only the player still has sprite eyes; enemies' faces are part of their Spine character.
            if (GoList.HasValue("DeadEyes"))
            {
                if (eyesFollowMouse != null)
                    eyesFollowMouse.gameObject.SetActive(false);
                GoList.GetValue("DeadEyes").SetActive(true);
            }
        }

        protected bool TrySetAnimation(int trackIndex, string animationName, bool loop)
        {
            if (!HasSkeletonAnimation(animationName))
                return false;

            skeletonAnimation.AnimationState.SetAnimation(trackIndex, animationName, loop);
            return true;
        }

        protected bool TryAddAnimation(int trackIndex, string animationName, bool loop, float delay)
        {
            if (!HasSkeletonAnimation(animationName))
                return false;

            skeletonAnimation.AnimationState.AddAnimation(trackIndex, animationName, loop, delay);
            return true;
        }

        protected bool HasSkeletonAnimation(string animationName)
        {
            return skeletonAnimation != null &&
                   skeletonAnimation.Skeleton?.Data?.FindAnimation(animationName) != null;
        }
    }
}

