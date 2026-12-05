using System.Collections.Generic;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Eldoria.Gameplay
{
    /// <summary>
    /// Local player controller (GDD Table 2.1): WASD 8-directional movement decoupled from mouse /
    /// right-stick aiming, dodge-roll with i-frames, skill slots, potion and interact.
    /// Reads the project-wide "Player" action map so keybinds can be remapped from the Settings UI.
    /// </summary>
    [RequireComponent(typeof(KinematicMotor2D), typeof(PlayerCombatant), typeof(SkillCaster))]
    [DisallowMultipleComponent]
    public class PlayerController : MonoBehaviour
    {
        public const float MinAimSensitivity = 0.1f;
        public const float MaxAimSensitivity = 3f;

        [Header("Input")]
        [Tooltip("Only the owning client reads input. The Network module toggles this for remote players.")]
        [SerializeField] private bool readLocalInput = true;
        [SerializeField] private string actionMapName = "Player";

        [Header("Aim")]
        [SerializeField, Range(MinAimSensitivity, MaxAimSensitivity)] private float aimSensitivity = 1f;
        [Tooltip("Right-stick turn rate (deg/s) at 1.0x sensitivity.")]
        [SerializeField] private float stickTurnRate = 720f;
        [SerializeField, Range(0.05f, 0.25f)] private float stickDeadzone = 0.15f;

        [Header("Dodge (GDD: 0.25s dash, 0.2s i-frames, ignores unit collision)")]
        [SerializeField] private float dodgeDistance = 3.5f;
        [SerializeField] private float dodgeDuration = 0.25f;
        [SerializeField] private float dodgeInvulnerability = 0.2f;
        [SerializeField] private float dodgeCooldown = 0.8f;

        [Header("Interact")]
        [SerializeField] private float interactRadius = 1.5f;

        [Header("Presentation (optional)")]
        [SerializeField] private SpriteRenderer bodySprite;
        [Tooltip("Optional. Driven with the parameters of Art/Animations/Player.controller (InputX, InputY, isWalking, LastInputX, LastInputY).")]
        [SerializeField] private Animator animator;
        [Tooltip("Per-class art (Art/Animations/<Class>/<Class>.controller). Swapped in whenever the class changes.")]
        [SerializeField] private ClassVisual[] classVisuals;
        [Tooltip("Optional. Becomes PlayerSfxSet.Active if no scene set one, so the prefab has sound in any scene.")]
        [SerializeField] private PlayerSfxSet playerSfx;
        [SerializeField] private CameraRig2D cameraRig;

        private KinematicMotor2D motor;
        private PlayerCombatant combatant;
        private SkillCaster caster;
        private Camera worldCamera;

        private InputAction moveAction, lookAction, aimAction, dodgeAction, potionAction, interactAction;
        private readonly InputAction[] skillActions = new InputAction[5];
        private Vector2 aimDirection = Vector2.right;
        private float dodgeCooldownTimer;
        private readonly List<Collider2D> interactBuffer = new List<Collider2D>(8);

        private static readonly int InputXHash = Animator.StringToHash("InputX");
        private static readonly int InputYHash = Animator.StringToHash("InputY");
        private static readonly int LastInputXHash = Animator.StringToHash("LastInputX");
        private static readonly int LastInputYHash = Animator.StringToHash("LastInputY");
        private static readonly int IsWalkingHash = Animator.StringToHash("isWalking");
        private bool animatorHasMoveParams;
        private Vector2 lastMoveInput = Vector2.down;

        public Vector2 AimDirection => aimDirection;
        public bool IsDodging => motor != null && motor.IsDashing && dodgeActive;
        public float DodgeCooldownRemaining => Mathf.Max(0f, dodgeCooldownTimer);
        public bool ReadLocalInput { get => readLocalInput; set => readLocalInput = value; }

        /// <summary>Aim / right-stick sensitivity from the ESC settings, clamped to 0.1x–3.0x.</summary>
        public float AimSensitivity
        {
            get => aimSensitivity;
            set => aimSensitivity = Mathf.Clamp(value, MinAimSensitivity, MaxAimSensitivity);
        }

        /// <summary>Gamepad deadzone from the ESC settings, clamped to 5%–25%.</summary>
        public float StickDeadzone
        {
            get => stickDeadzone;
            set => stickDeadzone = Mathf.Clamp(value, 0.05f, 0.25f);
        }

        private bool dodgeActive;

        private void Awake()
        {
            motor = GetComponent<KinematicMotor2D>();
            combatant = GetComponent<PlayerCombatant>();
            caster = GetComponent<SkillCaster>();
            if (bodySprite == null) bodySprite = GetComponentInChildren<SpriteRenderer>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            animatorHasMoveParams = animator != null && animator.runtimeAnimatorController != null && HasParameter(animator, IsWalkingHash);

            int playerLayer = PhysicsLayers.PlayerLayer;
            if (playerLayer >= 0) gameObject.layer = playerLayer;

            motor.DashEnded += OnDashEnded;
            combatant.Died += OnDied;
            combatant.ClassChanged += ApplyClassVisual;
            ApplyClassVisual(); // the combatant already applied its starting class in its own Awake
            StatusVfxDriver.Ensure(gameObject);
            if (playerSfx != null && PlayerSfxSet.Active == null) PlayerSfxSet.Active = playerSfx;
            PlayerAudio.Ensure(gameObject);
            BindInput();
        }

        private void OnDestroy()
        {
            if (motor != null) motor.DashEnded -= OnDashEnded;
            if (combatant != null) combatant.Died -= OnDied;
            if (combatant != null) combatant.ClassChanged -= ApplyClassVisual;
        }

        private void OnEnable() => EnableInput();

        private void BindInput()
        {
            InputActionAsset asset = InputSystem.actions;
            InputActionMap map = asset != null ? asset.FindActionMap(actionMapName) : null;
            if (map == null)
            {
                Debug.LogWarning($"[PlayerController] Input action map '{actionMapName}' not found in the project-wide actions.", this);
                return;
            }

            moveAction = map.FindAction("Move");
            lookAction = map.FindAction("Look");
            aimAction = map.FindAction("Aim");
            dodgeAction = map.FindAction("Dodge");
            potionAction = map.FindAction("Potion");
            interactAction = map.FindAction("Interact");
            skillActions[(int)SkillSlot.Primary] = map.FindAction("PrimaryAttack");
            skillActions[(int)SkillSlot.Core] = map.FindAction("CoreSkill");
            skillActions[(int)SkillSlot.Skill1] = map.FindAction("Skill1");
            skillActions[(int)SkillSlot.Skill2] = map.FindAction("Skill2");
            skillActions[(int)SkillSlot.Hybrid] = map.FindAction("Skill3");
        }

        private void EnableInput()
        {
            // The map is shared project-wide (UI rebinding reads it too), so it is only ever enabled here.
            if (readLocalInput) moveAction?.actionMap?.Enable();
        }

        public void SetCameraRig(CameraRig2D rig)
        {
            cameraRig = rig;
            worldCamera = rig != null ? rig.GetComponent<Camera>() : null;
        }

        private void Update()
        {
            if (dodgeCooldownTimer > 0f) dodgeCooldownTimer -= Time.deltaTime;
            if (IsDodging) EmitDodgeTrail();
            if (combatant.IsDead) return;

            if (motor.IsStunned) motor.SetMoveInput(Vector2.zero);
            else if (readLocalInput) ReadInput();

            if (animatorHasMoveParams) UpdateAnimator();
            // Directional animation clips already face left/right, so only flip plain sprites.
            else if (bodySprite != null && Mathf.Abs(aimDirection.x) > 0.05f) bodySprite.flipX = aimDirection.x < 0f;
            if (cameraRig != null) cameraRig.AimDirection = aimDirection;
        }

        private void ReadInput()
        {
            Vector2 move = moveAction != null ? moveAction.ReadValue<Vector2>() : Vector2.zero;
            SetMoveInput(move);
            UpdateAim();

            if (dodgeAction != null && dodgeAction.WasPressedThisFrame()) TryDodge(move);
            if (potionAction != null && potionAction.WasPressedThisFrame()) combatant.TryDrinkPotion();
            if (interactAction != null && interactAction.WasPressedThisFrame()) TryInteract();

            for (int i = 0; i < skillActions.Length; i++)
            {
                InputAction action = skillActions[i];
                // Holding the primary button keeps attacking (ARPG convention); other skills fire on press.
                bool pressed = action != null && (i == (int)SkillSlot.Primary ? action.IsPressed() : action.WasPressedThisFrame());
                if (pressed) caster.TryCast((SkillSlot)i, aimDirection);
            }
        }

        /// <summary>Movement input in [-1,1]²; scaled down while a skill roots or slows the caster.</summary>
        public void SetMoveInput(Vector2 move)
        {
            float scale = caster.IsCasting ? caster.CurrentMoveSpeedScale : 1f;
            motor.SetMoveInput(Vector2.ClampMagnitude(move, 1f) * scale);
        }

        private void UpdateAim()
        {
            // "Look" is bound to the right stick only; the mouse aims through the absolute "Aim" pointer position.
            Vector2 stick = lookAction != null ? lookAction.ReadValue<Vector2>() : Vector2.zero;

            if (stick.magnitude > stickDeadzone)
            {
                // Twin-stick: rotate toward the stick direction at a sensitivity-scaled turn rate.
                float maxDelta = stickTurnRate * aimSensitivity * Mathf.Deg2Rad * Time.deltaTime;
                Vector3 rotated = Vector3.RotateTowards(aimDirection, stick.normalized, maxDelta, 0f);
                aimDirection = ((Vector2)rotated).normalized;
                return;
            }

            if (aimAction == null) return;
            if (worldCamera == null) worldCamera = Camera.main;
            if (worldCamera == null) return;

            Vector2 screen = aimAction.ReadValue<Vector2>();
            Vector3 world = worldCamera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -worldCamera.transform.position.z));
            Vector2 toCursor = (Vector2)world - motor.Position;
            if (toCursor.sqrMagnitude > 1e-4f) aimDirection = toCursor.normalized;
        }

        private void UpdateAnimator()
        {
            Vector2 move = motor.IsDashing ? motor.Velocity.normalized : motor.MoveInput;
            bool walking = move.sqrMagnitude > 0.01f;
            if (walking) lastMoveInput = move;
            animator.SetBool(IsWalkingHash, walking);
            animator.SetFloat(InputXHash, move.x);
            animator.SetFloat(InputYHash, move.y);
            animator.SetFloat(LastInputXHash, lastMoveInput.x);
            animator.SetFloat(LastInputYHash, lastMoveInput.y);
        }

        /// <summary>Sets the per-class art (e.g. from a sandbox or spawner) and applies it to the current class.</summary>
        public void SetClassVisuals(ClassVisual[] visuals)
        {
            classVisuals = visuals;
            ApplyClassVisual();
        }

        public SpriteRenderer BodySprite => bodySprite;
        public event System.Action Dodged;

        /// <summary>
        /// Class idle clips animate the Transform (a small breathing bob on localPosition/localScale). On the root that
        /// would pin the physics body to the clip's position and shrink the hitbox, so the sprite and animator live on a
        /// "Visual" child instead. Moves them there if they were set up on the root.
        /// </summary>
        private void EnsureVisualChild()
        {
            if (bodySprite == null || bodySprite.gameObject != gameObject) return;

            var visual = new GameObject("Visual");
            visual.layer = gameObject.layer;
            visual.transform.SetParent(transform, false);
            SpriteRenderer moved = visual.AddComponent<SpriteRenderer>();
            moved.sprite = bodySprite.sprite;
            moved.color = bodySprite.color;
            moved.sharedMaterial = bodySprite.sharedMaterial;
            moved.sortingLayerID = bodySprite.sortingLayerID;
            moved.sortingOrder = bodySprite.sortingOrder;
            moved.flipX = bodySprite.flipX;

            RuntimeAnimatorController controllerAsset = null;
            if (animator != null && animator.gameObject == gameObject)
            {
                controllerAsset = animator.runtimeAnimatorController;
                Destroy(animator);
                animator = null;
            }
            Destroy(bodySprite);
            bodySprite = moved;
            if (controllerAsset != null) animator = visual.AddComponent<Animator>();
            if (animator != null) animator.runtimeAnimatorController = controllerAsset;
        }

        public RuntimeAnimatorController CurrentAnimatorController => animator != null ? animator.runtimeAnimatorController : null;

        private void ApplyClassVisual()
        {
            if (classVisuals == null || combatant == null || combatant.Class == null) return;
            CharacterClassType type = combatant.Class.ClassType;
            foreach (ClassVisual visual in classVisuals)
            {
                if (visual.ClassType != type || visual.Animator == null) continue;
                if (bodySprite == null) return; // no renderer to animate

                EnsureVisualChild();
                if (animator == null) animator = bodySprite.gameObject.AddComponent<Animator>();
                if (animator.runtimeAnimatorController != visual.Animator)
                {
                    animator.runtimeAnimatorController = visual.Animator;
                    if (visual.IdleSprite != null) bodySprite.sprite = visual.IdleSprite; // no stale frame before the first update
                }
                bodySprite.color = Color.white;
                bodySprite.flipX = false;
                animatorHasMoveParams = HasParameter(animator, IsWalkingHash);
                if (animatorHasMoveParams && isActiveAndEnabled) UpdateAnimator(); // keep facing across the swap
                return;
            }
        }

        private static bool HasParameter(Animator target, int hash)
        {
            foreach (AnimatorControllerParameter p in target.parameters)
                if (p.nameHash == hash) return true;
            return false;
        }

        /// <summary>Overrides the aim (AI-driven bots, network replication, tests).</summary>
        public void SetAim(Vector2 direction)
        {
            if (direction.sqrMagnitude > 1e-6f) aimDirection = direction.normalized;
        }

        /// <summary>
        /// Dodge-roll: 0.25s impulse dash toward the move input (or aim when standing still),
        /// 0.2s of i-frames, passing through units but still blocked by walls.
        /// </summary>
        public bool TryDodge(Vector2 moveDirection)
        {
            if (combatant.IsDead || motor.IsDashing || motor.IsStunned || dodgeCooldownTimer > 0f) return false;

            Vector2 dir = moveDirection.sqrMagnitude > 0.01f ? moveDirection.normalized : aimDirection;
            caster.Interrupt();
            motor.BeginDash(dir, dodgeDistance, dodgeDuration, PhysicsLayers.UnitMask);
            combatant.SetInvulnerable(dodgeInvulnerability);
            motor.KnockbackImmune = true;
            dodgeActive = true;
            dodgeCooldownTimer = dodgeCooldown;
            Dodged?.Invoke();
            return true;
        }

        private float trailTimer;

        /// <summary>Shared dodge trail (SharedVfxSet.DodgeTrail), dropped behind the body while dodging.</summary>
        private void EmitDodgeTrail()
        {
            SharedVfxSet set = SharedVfxSet.Active;
            if (set == null || !set.DodgeTrail.IsValid) return;
            trailTimer -= Time.deltaTime;
            if (trailTimer > 0f) return;
            trailTimer = set.DodgeTrailInterval;
            SpriteVfx.Play(set.DodgeTrail, motor.Position, -motor.Velocity);
        }

        /// <summary>Twin Fangs of Dusk style refunds.</summary>
        public void RefundDodgeCooldown(float fraction)
        {
            dodgeCooldownTimer *= 1f - Mathf.Clamp01(fraction);
        }

        private void OnDashEnded()
        {
            if (!dodgeActive) return;
            dodgeActive = false;
            motor.KnockbackImmune = false;
        }

        private void TryInteract()
        {
            interactBuffer.Clear();
            ContactFilter2D filter = ContactFilter2D.noFilter; // loot & shrines are usually triggers
            Physics2D.OverlapCircle(motor.Position, interactRadius, filter, interactBuffer);

            IInteractable best = null;
            float bestDistance = float.MaxValue;
            foreach (Collider2D col in interactBuffer)
            {
                var interactable = col.GetComponentInParent<IInteractable>();
                if (interactable == null || !interactable.CanInteract(combatant.ClientId)) continue;
                float d = ((Vector2)col.transform.position - motor.Position).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = interactable; }
            }
            best?.InteractServer(combatant.ClientId);
        }

        private void OnDied()
        {
            caster.Interrupt();
            motor.SetMoveInput(Vector2.zero);
        }
    }
}
