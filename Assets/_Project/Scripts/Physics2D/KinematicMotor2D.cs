using System;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.PhysicsSystems
{
    /// <summary>
    /// Units that can be stunned (cannot move or act). Duration is reduced by crowd-control resistance:
    /// t = t_base · (1 − Tenacity), so Tenacity 1 (bosses) is immune — bosses are only stopped by Poise/Stagger.
    /// AI code should check <see cref="IsStunned"/> before acting.
    /// </summary>
    public interface IStunnable
    {
        bool IsStunned { get; }
        void ApplyStunServer(float baseDuration);
    }

    /// <summary>
    /// Top-down movement body shared by players and monsters (GDD §2.3.1 / §2.3.2).
    /// - Dynamic Rigidbody2D, zero gravity, linear damping μd = 12 for crisp stops.
    /// - Movement applies a force toward the desired velocity, clamped to the max speed.
    /// - Knockback follows Eq. (2.1): v = J / m · (1 − Tenacity) · dir.
    /// - Dash overrides velocity for a fixed duration (dodge-roll, dash skills).
    /// - Stun freezes movement input for t · (1 − Tenacity) seconds.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    [DisallowMultipleComponent]
    public class KinematicMotor2D : MonoBehaviour, IKnockbackable, IStunnable
    {
        /// <summary>Stuns shorter than this (after Tenacity) are ignored.</summary>
        public const float MinStunDuration = 0.05f;

        public const float DefaultLinearDamping = 12f;

        /// <summary>Team mass tiers from GDD Eq. (2.1).</summary>
        public const float MassStandard = 1f;
        public const float MassElite = 2.5f;
        public const float MassImmune = float.PositiveInfinity;

        [Header("Locomotion")]
        [SerializeField, Min(0f)] private float maxSpeed = 4.5f;
        [Tooltip("Max acceleration (m/s²) the movement force may produce. Must exceed damping × maxSpeed.")]
        [SerializeField, Min(1f)] private float maxAcceleration = 120f;
        [SerializeField, Min(0f)] private float linearDamping = DefaultLinearDamping;

        [Header("Knockback (Eq. 2.1)")]
        [Tooltip("1.0 = Standard mob, 2.5 = Elite. Tick 'Immune To Displacement' for bosses (m = ∞).")]
        [SerializeField, Min(0.01f)] private float massTier = MassStandard;
        [SerializeField] private bool immuneToDisplacement;
        [SerializeField, Range(0f, 1f)] private float tenacity;
        [Tooltip("Seconds the body ignores movement input after a knockback so the impulse is not cancelled.")]
        [SerializeField, Min(0f)] private float knockbackControlLock = 0.15f;

        private Rigidbody2D body;
        private Vector2 moveInput;
        private float controlLockTimer;
        private float stunTimer;

        private Vector2 dashVelocity;
        private float dashTimer;
        private LayerMask defaultExcludeLayers;

        public event Action<Vector2> KnockbackApplied;
        public event Action DashEnded;
        /// <summary>Raised with the effective (Tenacity-reduced) duration.</summary>
        public event Action<float> Stunned;

        public Rigidbody2D Body => body;
        public Vector2 Velocity => body.linearVelocity;
        public Vector2 Position => body.position;
        public Vector2 MoveInput => moveInput;
        public bool IsDashing => dashTimer > 0f;
        public bool IsControlLocked => controlLockTimer > 0f || IsDashing || IsStunned;
        public bool IsStunned => stunTimer > 0f;
        public float StunRemaining => Mathf.Max(0f, stunTimer);

        /// <summary>When true, incoming knockback is ignored (i-frames, super armor).</summary>
        public bool KnockbackImmune { get; set; }

        /// <summary>External multiplier applied by environmental effects such as Stormveil barometric pressure.</summary>
        public float ExternalMoveSpeedMultiplier { get; set; } = 1f;

        public float MaxSpeed
        {
            get => maxSpeed;
            set => maxSpeed = Mathf.Max(0f, value);
        }

        public float LinearDamping => linearDamping;

        // IKnockbackable
        public float Mass => immuneToDisplacement ? MassImmune : massTier;
        public float Tenacity => tenacity;

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            ConfigureBody();
        }

        private void OnValidate()
        {
            if (body == null) body = GetComponent<Rigidbody2D>();
            if (body != null) ConfigureBody();
        }

        private void ConfigureBody()
        {
            body.bodyType = RigidbodyType2D.Dynamic;
            body.gravityScale = 0f;
            body.linearDamping = linearDamping;
            body.angularDamping = 0f;
            body.constraints = RigidbodyConstraints2D.FreezeRotation;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            // Rigidbody2D cannot hold an infinite mass; immune bodies get a very heavy one so they are not shoved.
            body.mass = immuneToDisplacement ? 1000f : massTier;
            defaultExcludeLayers = body.excludeLayers;
        }

        /// <summary>Configures the physical profile at runtime (used by spawners / class setup).</summary>
        public void Configure(float speed, float mass, float tenacityValue, bool immune = false)
        {
            maxSpeed = Mathf.Max(0f, speed);
            massTier = Mathf.Max(0.01f, mass);
            tenacity = Mathf.Clamp01(tenacityValue);
            immuneToDisplacement = immune || float.IsInfinity(mass);
            if (body != null) ConfigureBody();
        }

        /// <summary>Desired direction in [-1,1]². Diagonal input is clamped so ‖v‖ never exceeds vmove.</summary>
        public void SetMoveInput(Vector2 direction)
        {
            moveInput = Vector2.ClampMagnitude(direction, 1f);
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;

            if (IsDashing)
            {
                body.linearVelocity = dashVelocity;
                dashTimer -= dt;
                if (dashTimer <= 0f) EndDash();
                return;
            }

            if (stunTimer > 0f) stunTimer -= dt;

            if (controlLockTimer > 0f)
            {
                controlLockTimer -= dt;
                return; // let damping bleed the knockback velocity off
            }

            float speedMult = Mathf.Clamp(ExternalMoveSpeedMultiplier, 0.25f, 2.0f);
            Vector2 target = IsStunned ? Vector2.zero : moveInput * (maxSpeed * speedMult);
            Vector2 accel = ComputeMovementAcceleration(body.linearVelocity, target, linearDamping, dt, maxAcceleration);
            body.AddForce(accel * body.mass, ForceMode2D.Force);
        }

        /// <summary>
        /// Acceleration that brings the current velocity to the target velocity in one step while
        /// pre-compensating Box2D's linear damping (v ← v / (1 + h·μd)). Clamped to maxAcceleration.
        /// </summary>
        public static Vector2 ComputeMovementAcceleration(Vector2 currentVelocity, Vector2 targetVelocity, float damping, float dt, float maxAccel)
        {
            if (dt <= 0f) return Vector2.zero;
            Vector2 preDampTarget = targetVelocity * (1f + damping * dt);
            Vector2 accel = (preDampTarget - currentVelocity) / dt;
            return Vector2.ClampMagnitude(accel, maxAccel);
        }

        /// <summary>
        /// GDD Eq. (2.1): v_knockback = J / m_target · (1 − Tenacity) · (p_target − p_source) / ‖p_target − p_source‖.
        /// Returns zero for immune (m = ∞) targets or coincident positions.
        /// </summary>
        public static Vector2 ComputeKnockbackVelocity(Vector2 sourcePosition, Vector2 targetPosition, float impulse, float mass, float tenacity)
        {
            if (impulse <= 0f || mass <= 0f || float.IsInfinity(mass) || float.IsNaN(mass)) return Vector2.zero;

            Vector2 offset = targetPosition - sourcePosition;
            float distance = offset.magnitude;
            if (distance < 1e-4f) return Vector2.zero;

            float speed = impulse / mass * (1f - Mathf.Clamp01(tenacity));
            return offset / distance * speed;
        }

        public void ApplyKnockbackServer(Vector2 sourcePosition, float impulseMagnitude)
        {
            if (KnockbackImmune || IsDashing) return;

            Vector2 deltaV = ComputeKnockbackVelocity(sourcePosition, body.position, impulseMagnitude, Mass, Tenacity);
            if (deltaV == Vector2.zero) return;

            // Impulse-momentum theorem: Δv = J / m, applied instantaneously.
            body.linearVelocity += deltaV;
            controlLockTimer = knockbackControlLock;
            KnockbackApplied?.Invoke(deltaV);
        }

        /// <summary>Crowd-control resistance applied to stun duration: t · (1 − Tenacity).</summary>
        public static float ComputeStunDuration(float baseDuration, float tenacity)
        {
            if (baseDuration <= 0f) return 0f;
            return baseDuration * (1f - Mathf.Clamp01(tenacity));
        }

        /// <summary>Same immunity rules as knockback: dashing / dodging / immune bodies are not stunned.</summary>
        public void ApplyStunServer(float baseDuration)
        {
            if (KnockbackImmune || IsDashing) return;
            float duration = ComputeStunDuration(baseDuration, Tenacity);
            if (duration < MinStunDuration) return;
            stunTimer = Mathf.Max(stunTimer, duration);
            Stunned?.Invoke(duration);
        }

        public void ClearStun() => stunTimer = 0f;

        /// <summary>
        /// Instant impulse dash: constant velocity for <paramref name="duration"/> seconds, damping suspended.
        /// <paramref name="ignoredLayers"/> lets the dash pass through units (dodge ignores unit collision).
        /// </summary>
        public void BeginDash(Vector2 direction, float distance, float duration, LayerMask ignoredLayers = default)
        {
            if (direction.sqrMagnitude < 1e-6f || duration <= 0f) return;

            dashVelocity = direction.normalized * (distance / duration);
            dashTimer = duration;
            controlLockTimer = 0f;
            body.linearDamping = 0f;
            body.excludeLayers = defaultExcludeLayers | ignoredLayers;
            body.linearVelocity = dashVelocity;
        }

        public void CancelDash()
        {
            if (IsDashing) EndDash();
        }

        private void EndDash()
        {
            dashTimer = 0f;
            body.linearDamping = linearDamping;
            body.excludeLayers = defaultExcludeLayers;
            // Carry momentum out of the dash at walking speed so the exit does not feel like a hard stop.
            body.linearVelocity = dashVelocity.normalized * Mathf.Min(maxSpeed, dashVelocity.magnitude);
            DashEnded?.Invoke();
        }

        /// <summary>Hard stop used by stuns, death and teleports.</summary>
        public void Halt()
        {
            CancelDash();
            moveInput = Vector2.zero;
            stunTimer = 0f;
            body.linearVelocity = Vector2.zero;
        }
    }
}
