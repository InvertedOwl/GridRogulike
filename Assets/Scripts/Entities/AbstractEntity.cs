using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cards.Actions;
using WorldEvents;
using Entities.Enemies;
using Grid;
using Spine.Unity;
using StateManager;
using TMPro;
using Types.Statuses;
using UnityEngine;
using UnityEngine.UI;
using Util;
using Random = UnityEngine.Random;

namespace Entities
{
    /// <summary>
    /// Anything that stands on the board: the player, enemies, allies and neutrals. Health and shield, statuses
    /// and their turn hooks, moving between tiles, its Spine animations, and the preview of what it plans to do
    /// (see <see cref="EntityIntentPreview"/>).
    /// </summary>
    public abstract class AbstractEntity : MonoBehaviour
    {
        private const float PlayerDamageShakeMagnitude = 0.08f;
        private const float EnemyDamageShakeMagnitude = 0.035f;
        private const float PlayerDamageShakeDamping = 8f;
        private const float EnemyDamageShakeDamping = 10f;
        // Where an entity stands relative to its tile's anchor.
        private static readonly Vector3 BoardLocalOffset = new Vector3(0f, 0f, -0.252f);

        // Makes each entity's own random predictably, in spawn order.
        public static RandomState guidRandom = RunInfo.NewRandom("eguid");

        public EyesFollowMouse eyesFollowMouse;
        public float initialHealth;
        public List<AbstractAction> plannedAction = new List<AbstractAction>();
        public AbstractEntityBehavior behavior;
        public GOList GoList;
        public SkeletonAnimation skeletonAnimation;
        // Actions to run at the start of this entity's next turn.
        public List<AbstractAction> nextTurnActions = new List<AbstractAction>();
        public float _health;
        public EntityType entityType = EntityType.Enemy;
        public Image turnIndicatorIcon;
        public Vector2Int positionRowCol;
        public ParticleSystem hurtSystem;
        public StatusManager statusManager;
        public HealthBarManager healthBarManager;
        [SerializeField] private Vector3 boardWorldEulerAngles = new Vector3(-70f, 0f, 0f);

        public RandomState EntityRandom = RunInfo.NewRandom(GenerateDeterministicId());

        private float _shield;
        private bool _isDead;
        private bool _planHovered;
        private float? _hurtSystemBaseSpeed;
        private Coroutine _blinkCoroutine;
        private Camera _hoverCamera;
        private EntityIntentPreview _intentPreview;

        private EntityIntentPreview IntentPreview => _intentPreview ??= new EntityIntentPreview(this);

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

        // Healing the player counts toward the heal stats. Health never goes above the maximum.
        public float Health
        {
            get => _health;
            set
            {
                if (entityType == EntityType.Player)
                {
                    int healed = Math.Max((int)(value - _health), 0);
                    BattleStats.HealDoneThisBattle += healed;
                    BattleStats.HealDoneThisTurn += healed;
                }

                _health = Math.Min(value, initialHealth);
            }
        }

        // Shield the player gains counts toward the shield stats.
        public float Shield
        {
            get => _shield;
            set
            {
                if (entityType == EntityType.Player)
                {
                    int gained = Math.Max((int)(value - _shield), 0);
                    BattleStats.ShieldDoneThisBattle += gained;
                    BattleStats.ShieldDoneThisTurn += gained;
                }

                _shield = value;
            }
        }

        // Allies keep their plans to themselves: their intent bubble, arrows and tile warnings only show while the
        // mouse is over them, never from the tiles they're aiming at.
        public bool HidesPlanUntilHovered => entityType == EntityType.Friendly;
        public bool IsPlanPreviewVisible => !HidesPlanUntilHovered || _planHovered;

        public void Start()
        {
            if (skeletonAnimation != null)
                _blinkCoroutine = StartCoroutine(Blink());
        }

        public void Update()
        {
            if (healthBarManager != null)
                healthBarManager.SetValues(Health, initialHealth, Shield);

            _planHovered = HidesPlanUntilHovered && IsMouseOverEntity();

            if ((entityType == EntityType.Enemy || entityType == EntityType.Friendly) && IntentPreview.HasArrows)
            {
                bool hovered = HidesPlanUntilHovered ? _planHovered : IsMouseOverEntity();
                IntentPreview.UpdateArrowVisibility(hovered, HidesPlanUntilHovered);
            }

            UpdateEntityHoverState();
            LookAtTarget();
        }

        protected virtual void UpdateEntityHoverState()
        {
        }

        #region Moving

        /// <summary>Puts the entity on a tile (it eases there), with a burst where it left.</summary>
        public void MoveEntity(Vector2Int newCoords)
        {
            EntityMoveFx.Play(this, positionRowCol, newCoords, BoardLocalOffset);

            positionRowCol = newCoords;
            GameObject currentHex = HexGridManager.Instance.GetWorldHexObject(positionRowCol);
            transform.SetParent(currentHex.transform.GetChild(3));

            Quaternion boardRotation = Quaternion.Euler(boardWorldEulerAngles);
            transform.rotation = boardRotation;

            LerpPosition lerpPosition = GetComponent<LerpPosition>();
            lerpPosition.targetLocation = BoardLocalOffset;
            lerpPosition.targetRotation = lerpPosition.isLocal ? transform.localRotation : boardRotation;
        }

        // The eyes watch the tile the entity plans to attack, or the player otherwise.
        private void LookAtTarget()
        {
            if (eyesFollowMouse == null)
                return;

            DirectionalAttackAction attack = plannedAction.OfType<DirectionalAttackAction>().LastOrDefault();
            Vector2Int target = attack != null
                ? HexGridManager.MoveHex(positionRowCol, attack.Direction, attack.Distance)
                : GameStateManager.Instance.GetCurrent<PlayingState>().player.positionRowCol;
            eyesFollowMouse.setTargetPosition = HexGridManager.GetHexCenter(target.x, target.y);
        }

        #endregion

        #region Turns and statuses

        public virtual void StartTurn()
        {
            if (!TryPreserveShieldOnStartTurn())
                _shield = 0;

            ForEachStatus(status => status.OnStartTurn());

            // Each queued action is its own play. In a fight they land one after another, over time.
            foreach (AbstractAction action in nextTurnActions)
            {
                WorldEventPipeline.ActivateResolved(
                    ModifyEvents(action.Activate(Cards.CardPlayContext.ForEntity(this, previewMode: false))),
                    this);
            }

            nextTurnActions.Clear();
        }

        public virtual void EndTurn()
        {
            ForEachStatus(status => status.OnEndTurn());
        }

        // A status (like Shield Carryover) can keep the shield through the start of the turn.
        private bool TryPreserveShieldOnStartTurn()
        {
            if (statusManager == null)
                return false;

            AbstractStatus preserving = statusManager.statusList.ToList()
                .FirstOrDefault(status => status.Amount > 0 && status.PreservesShieldOnStartTurn(this));
            preserving?.OnShieldPreservedStartTurn();
            return preserving != null;
        }

        /// <param name="sourcePosition">Where this will stand when the events land, if not here (see WorldEventPipeline.Apply).</param>
        /// <param name="plannedStatuses">Statuses this will have given itself by then (see WorldEventPipeline.Apply).</param>
        public List<AbstractWorldEvent> ModifyEvents(
            List<AbstractWorldEvent> events,
            bool previewMode = false,
            Vector2Int? sourcePosition = null,
            IReadOnlyList<AbstractStatus> plannedStatuses = null)
        {
            return WorldEventPipeline.Apply(
                events,
                this,
                previewMode: previewMode,
                sourcePosition: sourcePosition,
                plannedSourceStatuses: plannedStatuses);
        }

        /// <summary>Adds the status, stacking onto one of the same type if the entity already has it.</summary>
        public virtual void ApplyStatus(AbstractStatus abstractStatus)
        {
            if (abstractStatus == null || statusManager == null)
                return;

            // Poison's effect plays from StatusApplicationFx, which every caller runs right after this.
            if (abstractStatus is DizzyStatus)
                FXManager.Instance.TryPlay("StunExplosion", transform.position);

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

        /// <summary>Takes damage, shield first. Dies at zero health.</summary>
        public virtual void Damage(int damage, bool triggerDamageReceivedStatuses = true)
        {
            if (_isDead)
                return;

            PlayHurtParticles();

            float healthBeforeDamage = Health;
            float healthDamage = damage;
            if (Shield > 0)
            {
                float absorbed = Mathf.Min(Shield, damage);
                Shield -= absorbed;
                healthDamage = damage - absorbed;
            }

            // A status like Failsafe can hold back what would reach health. The number shown drops by as much.
            float heldBack = healthDamage - LimitHealthDamage(healthDamage);
            healthDamage -= heldBack;
            damage -= Mathf.RoundToInt(heldBack);

            Health -= healthDamage;
            Health = Mathf.Clamp(Health, 0, initialHealth);
            int healthDamageReceived = Mathf.Max(0, Mathf.RoundToInt(healthBeforeDamage - Health));
            if (triggerDamageReceivedStatuses && healthDamageReceived > 0)
                ForEachStatus(status => status.OnDamageReceived(healthDamageReceived));

            if (ScreenShake.Instance != null)
            {
                bool isPlayer = entityType == EntityType.Player;
                ScreenShake.Instance.Shake(
                    isPlayer ? PlayerDamageShakeMagnitude : EnemyDamageShakeMagnitude,
                    isPlayer ? PlayerDamageShakeDamping : EnemyDamageShakeDamping);
            }

            GameObject damageNumber = Instantiate(GoList.GetValue("DamageValueParticle"), transform);
            damageNumber.GetComponent<TextMeshPro>().text = damage.ToString();

            if (_health <= 0)
            {
                Die();
                return;
            }

            if (TrySetAnimation(0, "hurt", false))
                TryAddAnimation(0, "idle", true, 0f);
        }

        public bool StatusesBlockMovement(int distance)
        {
            if (statusManager == null)
                return false;

            if (!statusManager.statusList.ToList().Any(status => status.BlocksMovement(this, distance)))
                return false;

            Deck.Instance?.MarkPlayabilityDirty();
            return true;
        }

        protected void TriggerTurnResourcesReadyStatuses()
        {
            ForEachStatus(status => status.OnTurnResourcesReady());
        }

        // Lets each status hold back some of the damage about to reach health (see AbstractStatus.LimitHealthDamage).
        private float LimitHealthDamage(float healthDamage)
        {
            if (healthDamage <= 0f || statusManager == null)
                return healthDamage;

            foreach (AbstractStatus status in statusManager.statusList.ToList())
            {
                if (status.Amount > 0)
                    healthDamage = Mathf.Max(0f, status.LimitHealthDamage(healthDamage));
            }

            return healthDamage;
        }

        // Runs a hook on every status, over a copy of the list since a hook can add or remove statuses.
        private void ForEachStatus(Action<AbstractStatus> hook)
        {
            if (statusManager == null)
                return;

            foreach (AbstractStatus status in statusManager.statusList.ToList())
                hook(status);
        }

        public virtual void Die()
        {
            if (_isDead)
                return;

            _isDead = true;
            ForEachStatus(status => status.OnDeath());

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

        #endregion

        #region Plan preview

        /// <summary>Shows these planned actions as arrows and tile warnings, replacing any earlier preview.</summary>
        public virtual void HandleNextTurnActions(List<AbstractAction> actions)
        {
            IntentPreview.Show(actions);
        }

        public virtual void ClearNextTurnActionPreviews()
        {
            IntentPreview.ClearAll();
        }

        /// <summary>Clears one planned action's arrows and tile warnings, once it has happened.</summary>
        public virtual void ClearNextTurnActionPreviewForAction(AbstractAction action)
        {
            int actionIndex = plannedAction?.IndexOf(action) ?? -1;
            if (action != null && actionIndex >= 0)
                IntentPreview.ClearAction(actionIndex);
        }

        /// <summary>
        /// Where this entity's attack arrows start: the middle of its body, followed every frame. For a plan that
        /// starts from another hex (after a planned move), the same point carried over to that hex.
        /// </summary>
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

        // The centre of the visible body, or the entity's position when it has none.
        private Vector3 GetBodyCentre()
        {
            return TryGetBodyRenderer(out Renderer body) && body.bounds.size.sqrMagnitude > 0f
                ? body.bounds.center
                : transform.position;
        }

        /// <summary>The renderer of the visible body: its Spine character, or an enemy's sprite when it has none.</summary>
        internal bool TryGetBodyRenderer(out Renderer body)
        {
            body = null;
            if (skeletonAnimation != null && skeletonAnimation.isActiveAndEnabled &&
                skeletonAnimation.TryGetComponent(out MeshRenderer characterRenderer))
            {
                body = characterRenderer;
            }
            else if (TryGetComponent(out EnemyRig rig) && rig.Sprite != null && rig.Sprite.enabled)
            {
                body = rig.Sprite;
            }

            return body != null;
        }

        #endregion

        #region Mouse hover

        protected bool IsMouseOverEntity()
        {
            return IsMouseOver(hit => hit.GetComponentInParent<AbstractEntity>() == this);
        }

        internal bool IsMouseOverHex(Vector2Int hexPosition)
        {
            if (HexGridManager.Instance == null ||
                !HexGridManager.Instance._hexObjects.TryGetValue(hexPosition, out GameObject hexObject) ||
                hexObject == null)
            {
                return false;
            }

            Transform hex = hexObject.transform;
            return IsMouseOver(hit => hit == hex || hit.IsChildOf(hex));
        }

        // Whether the first 3D collider under the mouse matches, or failing that the first 2D one.
        private bool IsMouseOver(Func<Transform, bool> matches)
        {
            if (_hoverCamera == null)
                _hoverCamera = Camera.main;

            if (_hoverCamera == null)
                return false;

            Ray ray = _hoverCamera.ScreenPointToRay(Input.mousePosition);
            if (Physics.Raycast(ray, out RaycastHit hit3D, Mathf.Infinity) &&
                hit3D.collider != null &&
                matches(hit3D.collider.transform))
            {
                return true;
            }

            RaycastHit2D hit2D = Physics2D.GetRayIntersection(ray, Mathf.Infinity);
            return hit2D.collider != null && matches(hit2D.collider.transform);
        }

        #endregion

        #region Animation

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

        private IEnumerator Blink()
        {
            while (!_isDead)
            {
                yield return new WaitForSeconds(Random.Range(1.5f, 4.5f));

                if (_isDead || skeletonAnimation == null)
                    yield break;

                if (TrySetAnimation(1, "blink", false))
                    skeletonAnimation.AnimationState.AddEmptyAnimation(1, 0.1f, 0f);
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

        #endregion
    }
}
